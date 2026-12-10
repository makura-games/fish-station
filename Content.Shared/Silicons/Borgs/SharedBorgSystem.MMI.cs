using Content.Shared.Body.Components; // Fish-edit: отслеживаем поздний разум мозга
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Roles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs; // Fish-edit: verbo сброса роли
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
        SubscribeLocalEvent<MMIComponent, GetVerbsEvent<ActivationVerb>>(OnMmiGetVerbs); // Fish-edit: verbo сброса роли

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

        // Fish-start: фиксируем наличие разума до TransferTo, чтобы не выдавать гостевую роль занятому мозгу
        var brainHadMind = _mind.TryGetMind(brain, out var mindId, out var mindComp);
        if (brainHadMind)
        {
            _mind.TransferTo(mindId, ent.Owner, true, mind: mindComp);

            if (!_roles.MindHasRole<SiliconBrainRoleComponent>(mindId))
                _roles.MindAddRole(mindId, SiliconBrainRole, silent: true);
        }
        // Fish-end

        _appearance.SetData(ent.Owner, MMIVisuals.BrainPresent, true);

        OnMmiBrainInserted(ent, brain, brainHadMind); // Fish-edit: гостевая роль только пустого мозга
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

        OnMmiBrainRemoved(ent, args.Entity); // Fish-edit: убираем гостевую роль с мозга
    }
}
