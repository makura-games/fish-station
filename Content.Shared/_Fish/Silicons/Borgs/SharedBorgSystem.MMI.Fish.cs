using System.Diagnostics.CodeAnalysis;
using Content.Shared.Body.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Roles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Silicons.Borgs;

/// <summary>
/// Fish: сброс роли ММИ и гостевая роль мозга.
/// </summary>
public abstract partial class SharedBorgSystem
{
    private static readonly EntProtoId FishSiliconBrainRole = "MindRoleSiliconBrain";

    private void OnMmiGetVerbs(Entity<MMIComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;

        if (!CanResetMmiRole(ent, user, quiet: true))
            return;

        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("mmi-reset-role-verb-text"),
            Act = () => TryResetMmiRole(ent, user),
        });
    }

    /// <summary>
    /// Проверяет возможность сброса роли, не изменяя состояние сущностей.
    /// </summary>
    public bool CanResetMmiRole(Entity<MMIComponent> ent, EntityUid? user, bool quiet)
    {
        if (ent.Comp.BrainSlot.Item == null)
        {
            PopupResetUnavailable(ent, user, quiet);
            return false;
        }

        if (!_mind.TryGetMind(ent.Owner, out var mindId, out _) ||
            !_roles.MindHasRole<SiliconBrainRoleComponent>(mindId))
        {
            PopupResetUnavailable(ent, user, quiet);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Единая точка входа для сброса роли ММИ: OnEvent → TryDo → CanDo → Do.
    /// </summary>
    public bool TryResetMmiRole(Entity<MMIComponent> ent, EntityUid actor)
    {
        if (!CanResetMmiRole(ent, actor, quiet: false))
            return false;

        ResetMmiRole(ent, actor);
        return true;
    }

    /// <summary>
    /// Сбрасывает роль мозга, установленного в ММИ: мозг извлекается в руки игрока,
    /// а игрок становится призаком. Гостевая роль на самом ММИ не создаётся.
    /// </summary>
    private void ResetMmiRole(Entity<MMIComponent> ent, EntityUid actor)
    {
        var brain = ent.Comp.BrainSlot.Item;
        if (brain == null)
            return;

        if (ent.Comp.BrainSlot.ContainerSlot is { } containerSlot &&
            containerSlot.ContainedEntity == brain)
        {
            _container.Remove(brain.Value, containerSlot);
            _hands.TryPickupAnyHand(actor, brain.Value);
        }

        if (_mind.TryGetMind(brain.Value, out var brainMindId, out var brainMind))
            _mind.TransferTo(brainMindId, null, mind: brainMind);

        OnMmiRoleReset(ent);

        _popup.PopupEntity(Loc.GetString("mmi-reset-role-popup"), ent.Owner, actor, PopupType.Large);
    }

    private void PopupResetUnavailable(Entity<MMIComponent> ent, EntityUid? user, bool quiet)
    {
        if (quiet || user == null)
            return;

        _popup.PopupEntity(Loc.GetString("mmi-reset-role-unavailable"), ent.Owner, user.Value, PopupType.SmallCaution);
    }

    /// <summary>
    /// Позднее появление разума у мозга внутри ММИ (например, призрак занял гостевую роль).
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
            _roles.MindAddRole(mindId, FishSiliconBrainRole, silent: true);
    }

    /// <summary>
    /// Вызывается после сброса роли ММИ. Серверная реализация убирает гостевую роль с ММИ.
    /// </summary>
    protected virtual void OnMmiRoleReset(Entity<MMIComponent> ent) { }

    /// <summary>
    /// Вызывается при вставке мозга. <paramref name="brainHadMind"/> — был ли мозг занят до переноса разума.
    /// </summary>
    protected virtual void OnMmiBrainInserted(Entity<MMIComponent> ent, EntityUid brain, bool brainHadMind) { }

    /// <summary>
    /// Вызывается при извлечении мозга из ММИ.
    /// </summary>
    protected virtual void OnMmiBrainRemoved(Entity<MMIComponent> ent, EntityUid brain) { }
}
