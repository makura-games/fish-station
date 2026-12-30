using System.Linq;
using Content.Shared._Fish.Qol;
using Content.Server.Kitchen.Components;
using Content.Server.Power.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;

namespace Content.Server.Kitchen.EntitySystems;

public sealed partial class MicrowaveSystem
{
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;
    [Dependency] private SharedStorageSystem _fishDumpStorage = default!;

    /// <summary>
    /// Проверяет галочку экспериментальных QoL-параметров у игрока.
    /// </summary>
    public bool IsFishExperimentalQolEnabled(EntityUid user)
    {
        return _fishQol.IsEnabled(user);
    }

    [SubscribeLocalEvent]
    private void OnFishGetDumpableVerb(Entity<MicrowaveComponent> ent, ref GetDumpableVerbEvent args)
    {
        if (!_fishQol.IsEnabled(args.User))
            return;

        args.Verb = Loc.GetString("fish-dump-microwave-verb", ("machine", ent.Owner));
    }

    [SubscribeLocalEvent]
    private void OnFishDump(Entity<MicrowaveComponent> ent, ref DumpEvent args)
    {
        if (args.Handled || !_fishQol.IsEnabled(args.User))
            return;

        args.Handled = true;
        args.PlaySound = true;

        if (!(TryComp<ApcPowerReceiverComponent>(ent, out var apc) && apc.Powered)
            || ent.Comp.Broken
            || HasComp<ActiveMicrowaveComponent>(ent))
        {
            _popupSystem.PopupEntity(Loc.GetString("fish-dump-microwave-nothing"), ent, args.User);
            return;
        }

        var moved = 0;
        var leftover = 0;
        foreach (var item in args.DumpQueue.ToArray())
        {
            if (TerminatingOrDeleted(item)
                || !TryComp<ItemComponent>(item, out var itemComp)
                || HasComp<UnremoveableComponent>(item)
                || HasComp<StorageComponent>(item))
            {
                leftover++;
                continue;
            }

            if (_item.GetSizePrototype(itemComp.Size) > _item.GetSizePrototype(ent.Comp.MaxItemSize)
                || ent.Comp.Storage.Count >= ent.Comp.Capacity)
            {
                leftover++;
                continue;
            }

            if (_container.Insert(item, ent.Comp.Storage))
                moved++;
            else
                leftover++;
        }

        if (moved > 0)
        {
            UpdateUserInterfaceState(ent, ent.Comp);
            _popupSystem.PopupEntity(
                Loc.GetString("fish-dump-microwave-result", ("moved", moved), ("left", leftover)),
                ent,
                args.User);
            return;
        }

        _popupSystem.PopupEntity(Loc.GetString("fish-dump-microwave-nothing"), ent, args.User);
    }

    /// <summary>
    /// Кладёт извлечённое содержимое микроволновки в сумку в руке.
    /// </summary>
    public bool TryStowMicrowaveContents(Entity<MicrowaveComponent> ent, EntityUid user)
    {
        if (!_fishQol.IsEnabled(user))
            return false;

        var moved = 0;
        foreach (var item in ent.Comp.Storage.ContainedEntities.ToArray())
        {
            if (TryStowFishItemIntoHeldStorage(user, item, ent.Comp.Storage))
                moved++;
        }

        if (moved <= 0)
            return false;

        _popupSystem.PopupEntity(Loc.GetString("fish-stow-microwave-result", ("moved", moved)), ent, user);
        return !HasContents(ent.Comp);
    }

    /// <summary>
    /// Кладёт предмет во все сумки в руках, пока он не уйдёт из микроволновки целиком.
    /// </summary>
    private bool TryStowFishItemIntoHeldStorage(EntityUid user, EntityUid item, Robust.Shared.Containers.BaseContainer source)
    {
        foreach (var held in _handsSystem.EnumerateHeld(user))
        {
            if (!TryComp<StorageComponent>(held, out var storage))
                continue;

            _fishDumpStorage.Insert(held, item, out _, user: user, storageComp: storage, playSound: false);
            if (TerminatingOrDeleted(item) || !source.Contains(item))
                return true;
        }

        return false;
    }
}
