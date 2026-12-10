using Content.Shared.Body.Components; // Fish-edit: сброс роли ММИ
using Content.Shared.Mind; // Fish-edit: сброс роли ММИ
using Content.Shared.Mind.Components;
using Content.Shared.Popups; // Fish-edit: сброс роли ММИ
using Content.Shared.Roles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs; // Fish-edit: сброс роли ММИ
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared.Silicons.Borgs;

public abstract partial class SharedBorgSystem
{
    private static readonly EntProtoId SiliconBrainRole = "MindRoleSiliconBrain";

    public void InitializeMMI()
    {
        SubscribeLocalEvent<MMIComponent, ComponentInit>(OnMMIInit);
        SubscribeLocalEvent<MMIComponent, EntInsertedIntoContainerMessage>(OnMMIEntityInserted);
        SubscribeLocalEvent<MMIComponent, MindAddedMessage>(OnMMIMindAdded);
        SubscribeLocalEvent<MMIComponent, MindRemovedMessage>(OnMMIMindRemoved);

        SubscribeLocalEvent<MMIComponent, EntRemovedFromContainerMessage>(OnMMILinkedRemoved);
        SubscribeLocalEvent<MMIComponent, GetVerbsEvent<ActivationVerb>>(OnMmiGetVerbs); // Fish-edit: сброс роли ММИ

        // Позднее появление разума у мозга внутри ММИ (например, призрак занял гост роль).
        SubscribeLocalEvent<BrainComponent, MindAddedMessage>(OnMmiBrainMindAdded); // Fish-edit: поздний разум мозга в ММИ
    }

    private void OnMMIInit(Entity<MMIComponent> ent, ref ComponentInit args)
    {
        _itemSlots.AddItemSlot(ent.Owner, ent.Comp.BrainSlotId, ent.Comp.BrainSlot);
    }

    private void OnMMIEntityInserted(Entity<MMIComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (_timing.ApplyingState)
            return; // The changes are already networked with the same game state

        if (args.Container.ID != ent.Comp.BrainSlotId)
            return;

        var brain = args.Entity;

        if (_mind.TryGetMind(brain, out var mindId, out var mindComp))
        {
            _mind.TransferTo(mindId, ent.Owner, true, mind: mindComp);

            if (!_roles.MindHasRole<SiliconBrainRoleComponent>(mindId))
                _roles.MindAddRole(mindId, SiliconBrainRole, silent: true);
        }

        _appearance.SetData(ent.Owner, MMIVisuals.BrainPresent, true);

        // Мозг вставлен в ММИ — если у него нет разума, делаем его гост ролью.
        OnMmiBrainInserted(ent, brain); // Fish-edit: гост роль мозга
    }

    private void OnMMIMindAdded(Entity<MMIComponent> ent, ref MindAddedMessage args)
    {
        _appearance.SetData(ent.Owner, MMIVisuals.HasMind, true);
    }

    private void OnMMIMindRemoved(Entity<MMIComponent> ent, ref MindRemovedMessage args)
    {
        _appearance.SetData(ent.Owner, MMIVisuals.HasMind, false);
    }

    private void OnMMILinkedRemoved(Entity<MMIComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (_timing.ApplyingState)
            return; // The changes are already networked with the same game state

        if (args.Container.ID != ent.Comp.BrainSlotId)
            return;

        if (_mind.TryGetMind(ent, out var mindId, out var mindComp))
        {
            _mind.TransferTo(mindId, args.Entity, true, mind: mindComp);

            if (_roles.MindHasRole<SiliconBrainRoleComponent>(mindId))
                _roles.MindRemoveRole<SiliconBrainRoleComponent>(mindId);
        }

        _appearance.SetData(ent, MMIVisuals.BrainPresent, false);

        // Мозг извлечён из ММИ — убираем гост роль с него, если она была.
        OnMmiBrainRemoved(ent, args.Entity); // Fish-edit: убираем гост роль мозга
    }

    // Fish-start: сброс роли ММИ и гост роль мозга
    private void OnMmiGetVerbs(Entity<MMIComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var brain = ent.Comp.BrainSlot.Item;
        if (brain == null)
            return;

        // Сброс роли возможен только если в ММИ установлен мозг с разумом и ролью SiliconBrainRole
        if (!_mind.TryGetMind(ent.Owner, out var mindId, out _))
            return;

        if (!_roles.MindHasRole<SiliconBrainRoleComponent>(mindId))
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("mmi-reset-role-verb-text"),
            Act = () => ResetMmiRole(ent, user),
        });
    }

    /// <summary>
    /// Сбрасывает роль мозга, установленного в ММИ: мозг извлекается в руки игрока,
    /// а сам игрок становится призаком. Гост роль на ММИ не создаётся.
    /// </summary>
    private void ResetMmiRole(Entity<MMIComponent> ent, EntityUid actor)
    {
        var brain = ent.Comp.BrainSlot.Item;
        if (brain == null)
            return;

        // Извлекаем мозг из слота ММИ. Срабатывает OnMMILinkedRemoved — снимет SiliconBrainRoleComponent
        // и перенесёт разум обратно в мозг. Мозг выдаём в руки.
        if (ent.Comp.BrainSlot.ContainerSlot is { } containerSlot &&
            containerSlot.ContainedEntity == brain)
        {
            _container.Remove(brain.Value, containerSlot);
            _hands.TryPickupAnyHand(actor, brain.Value);
        }

        // Теперь разум находится в мозге. Переносим его в null, делая игрока призаком.
        if (_mind.TryGetMind(brain.Value, out var brainMindId, out var brainMind))
            _mind.TransferTo(brainMindId, null, mind: brainMind);

        // На всякий случай убираем гост роль с ММИ, если она там осталась.
        OnMmiRoleReset(ent);

        _popup.PopupEntity(Loc.GetString("mmi-reset-role-popup"), ent.Owner, actor, PopupType.Large);
    }

    /// <summary>
    /// Позднее появление разума у мозга внутри ММИ (например, призрак занял гостевую роль).
    /// Переносит разум в ММИ, как при обычной вставке мозга.
    /// </summary>
    private void OnMmiBrainMindAdded(Entity<BrainComponent> brain, ref MindAddedMessage args)
    {
        if (_timing.ApplyingState)
            return;

        if (!_container.TryGetContainingContainer(brain.Owner, out var container))
            return;

        if (!TryComp<MMIComponent>(container.Owner, out var mmi) || container.ID != mmi.BrainSlotId)
            return;

        if (!_mind.TryGetMind(brain.Owner, out var mindId, out var mind))
            return;

        _mind.TransferTo(mindId, container.Owner, true, mind: mind);

        if (!_roles.MindHasRole<SiliconBrainRoleComponent>(mindId))
            _roles.MindAddRole(mindId, SiliconBrainRole, silent: true);
    }

    /// <summary>
    /// Вызывается после сброса roli на ММИ. Серверная реализация убирает гостевую роль с ММИ.
    /// </summary>
    protected virtual void OnMmiRoleReset(Entity<MMIComponent> ent) { }

    /// <summary>
    /// Вызывается когда мозг вставлен в ММИ. Серверная реализация делает мозг гостевой ролью,
    /// если у него нет разума.
    /// </summary>
    protected virtual void OnMmiBrainInserted(Entity<MMIComponent> ent, EntityUid brain) { }

    /// <summary>
    /// Вызывается когда мозг извлечён из ММИ. Серверная реализация убирает гостевую роль с мозга.
    /// </summary>
    protected virtual void OnMmiBrainRemoved(Entity<MMIComponent> ent, EntityUid brain) { }
    // Fish-end
}
