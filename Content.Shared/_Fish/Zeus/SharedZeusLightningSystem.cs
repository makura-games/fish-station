using Content.Shared.Electrocution;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared._Fish.Zeus;

/// <summary>
/// Вживление имплантов Зевса без шприца и иммунитет владельца к электричеству.
/// </summary>
public sealed partial class SharedZeusLightningSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ZeusLightningImplantComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<ZeusLightningImplantComponent, ImplantImplantedEvent>(OnImplanted);
        SubscribeLocalEvent<ZeusLightningImplantComponent, ImplantRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<ZeusElectricityImmunityComponent, ElectrocutionAttemptEvent>(OnImmuneElectrocution);
    }

    private void OnUseInHand(Entity<ZeusLightningImplantComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryImplantSelf(ent, args.User))
            args.Handled = true;
    }

    private void OnImplanted(Entity<ZeusLightningImplantComponent> ent, ref ImplantImplantedEvent args)
    {
        EnsureComp<ZeusElectricityImmunityComponent>(args.Implanted);
    }

    private void OnRemoved(Entity<ZeusLightningImplantComponent> ent, ref ImplantRemovedEvent args)
    {
        if (TerminatingOrDeleted(args.Implanted))
            return;

        if (!HasAnyZeusImplant(args.Implanted, ent.Owner))
            RemComp<ZeusElectricityImmunityComponent>(args.Implanted);
    }

    private void OnImmuneElectrocution(Entity<ZeusElectricityImmunityComponent> ent, ref ElectrocutionAttemptEvent args)
    {
        args.Cancel();
    }

    /// <summary>
    /// Пытается мгновенно вживить имплант Зевса в пользователя.
    /// </summary>
    public bool TryImplantSelf(Entity<ZeusLightningImplantComponent> implant, EntityUid user)
    {
        if (!CanImplantSelf(implant, user))
            return false;

        // Вживление только на сервере: контейнер имплантов авторитетен.
        if (_net.IsClient)
            return true;

        if (!TryComp<SubdermalImplantComponent>(implant, out var subdermal))
            return false;

        var implantedComp = EnsureComp<ImplantedComponent>(user);
        subdermal.ImplantedEntity = user;
        Dirty(implant.Owner, subdermal);

        if (!_container.Insert(implant.Owner, implantedComp.ImplantContainer))
        {
            subdermal.ImplantedEntity = null;
            Dirty(implant.Owner, subdermal);
            _popup.PopupEntity(Loc.GetString("fish-zeus-implant-fail-insert"), user, user);
            return false;
        }

        if (!implantedComp.ImplantContainer.Contains(implant.Owner))
        {
            subdermal.ImplantedEntity = null;
            Dirty(implant.Owner, subdermal);
            _popup.PopupEntity(Loc.GetString("fish-zeus-implant-fail-insert"), user, user);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("fish-zeus-implant-success"), user, user);
        return true;
    }

    /// <summary>
    /// Проверяет, можно ли вживить имплант Зевса в пользователя.
    /// </summary>
    public bool CanImplantSelf(Entity<ZeusLightningImplantComponent> implant, EntityUid user, bool quiet = false)
    {
        if (!HasComp<MobStateComponent>(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-zeus-implant-fail-not-mob"), user, user);
            return false;
        }

        if (!_hands.IsHolding(user, implant.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-zeus-implant-fail-not-in-hand"), user, user);
            return false;
        }

        if (TryComp<SubdermalImplantComponent>(implant, out var subdermal) &&
            !_whitelist.CheckBoth(user, subdermal.Blacklist, subdermal.Whitelist))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-zeus-implant-fail-whitelist"), user, user);
            return false;
        }

        // Та же отменяемая проверка, что у обычного имплантера: КПБ запрещает установку.
        var attempt = new AddImplantAttemptEvent(user, user, implant.Owner, implant.Owner);
        RaiseLocalEvent(user, attempt);
        if (attempt.Cancelled)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-zeus-implant-fail-whitelist"), user, user);
            return false;
        }

        if (HasSameImplant(user, implant.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-zeus-implant-fail-duplicate"), user, user);
            return false;
        }

        return true;
    }

    private bool HasSameImplant(EntityUid user, EntityUid implant)
    {
        if (!TryComp<ImplantedComponent>(user, out var implanted))
            return false;

        var proto = Prototype(implant);
        foreach (var contained in implanted.ImplantContainer.ContainedEntities)
        {
            if (contained != implant && Prototype(contained) == proto)
                return true;
        }

        return false;
    }

    private bool HasAnyZeusImplant(EntityUid user, EntityUid removed)
    {
        if (!TryComp<ImplantedComponent>(user, out var implanted))
            return false;

        foreach (var contained in implanted.ImplantContainer.ContainedEntities)
        {
            if (contained != removed && HasComp<ZeusLightningImplantComponent>(contained))
                return true;
        }

        return false;
    }
}
