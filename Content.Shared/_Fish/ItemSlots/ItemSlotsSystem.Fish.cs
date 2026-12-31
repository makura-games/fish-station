namespace Content.Shared.Containers.ItemSlots;

public sealed partial class ItemSlotsSystem
{
    /// <summary>
    /// Вставляет предмет в подходящий слот с учётом приоритета слота.
    /// Проверка вставки выполняется один раз внутри <see cref="TryInsert(EntityUid, ItemSlot, EntityUid, EntityUid?, bool)"/>.
    /// </summary>
    public bool TryInsertByPriority(EntityUid uid, ItemSlotsComponent slots, EntityUid item, EntityUid? user)
    {
        var candidates = new List<ItemSlot>();
        foreach (var slot in slots.Slots.Values)
        {
            if (slot.InsertOnInteract)
                candidates.Add(slot);
        }

        candidates.Sort(SortInsertPriority);

        foreach (var slot in candidates)
        {
            if (TryInsert(uid, slot, item, user))
                return true;
        }

        return false;
    }

    private static int SortInsertPriority(ItemSlot a, ItemSlot b)
    {
        var aEmpty = !a.HasItem;
        var bEmpty = !b.HasItem;

        if (aEmpty != bEmpty)
            return aEmpty ? -1 : 1;

        return a.Priority.CompareTo(b.Priority);
    }
}
