using Content.Shared._Fish.Ipc.Modules;
using Content.Shared.Emp;
using Content.Shared.PowerCell.Components;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Content.Shared.PowerCell;

public sealed partial class PowerCellSystem
{
    private void OnIpcCellEmpAttempt(Entity<PowerCellComponent> ent, ref EmpAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var parent = Transform(ent).ParentUid;
        if (HasComp<FishIpcEmpScreenHostComponent>(parent)
            && TryComp<PowerCellSlotComponent>(parent, out var slot)
            && _itemSlots.TryGetSlot(parent, slot.CellSlotId, out var itemSlot)
            && itemSlot.Item == ent.Owner)
        {
            args.Cancelled = true;
            return;
        }

        RelayToCellSlot(ent, ref args);
    }
}
