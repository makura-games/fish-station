using Content.Shared._Fish.Qol;
using Content.Shared.ActionBlocker;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;

namespace Content.Shared._Fish.ItemSlots;

/// <summary>
/// Позволяет вставить предмет из открытого хранилища в устройство в руке:
/// держим фонарик и нажимаем на батарейку в сумке.
/// </summary>
public sealed partial class FishItemSlotReverseInsertSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ItemComponent, InteractUsingEvent>(OnInteractUsing, after: [typeof(ItemSlotsSystem)]);
    }

    private void OnInteractUsing(Entity<ItemComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || args.Used == ent.Owner || !_fishQol.IsEnabled(args.User))
            return;

        if (!TryComp<ItemSlotsComponent>(args.Used, out var slots))
            return;

        if (!_actionBlocker.CanInteract(args.User, ent) || !_hands.IsHolding(args.User, args.Used, out _))
            return;

        foreach (var slot in slots.Slots.Values)
        {
            if (!slot.InsertOnInteract || !_itemSlots.CanInsert(args.Used, slot, ent, args.User))
                continue;

            if (!_itemSlots.TryInsert(args.Used, slot, ent, args.User))
                continue;

            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("fish-slot-reverse-insert", ("item", ent.Owner), ("device", args.Used)), args.Used, args.User);
            return;
        }
    }
}
