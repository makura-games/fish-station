using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    private void InitializeMMIServer()
    {
        SubscribeLocalEvent<MMIComponent, UseInHandEvent>(OnMMIUseInHand, before: [typeof(ToggleableGhostRoleSystem)]);
    }

    private void OnMMIUseInHand(Entity<MMIComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (_itemSlotsSystem.GetItemOrNull(ent.Owner, ent.Comp.BrainSlotId) != null)
            return;

        _popup.PopupEntity(Loc.GetString("mmi-no-brain"), ent.Owner, args.User);
        args.Handled = true;
    }

    protected override void OnMMILinkedRemoved(Entity<MMIComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        base.OnMMILinkedRemoved(ent, ref args);

        if (args.Container.ID != ent.Comp.BrainSlotId)
            return;

        if (HasComp<GhostTakeoverAvailableComponent>(ent.Owner))
            _toggleableGhostRole.Wipe(ent.Owner);
    }
}
