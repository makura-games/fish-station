using System.Linq;
using Content.Shared._Fish.Qol;
using Content.Shared.Chemistry.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Kitchen.Components;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;

namespace Content.Shared.Kitchen.EntitySystems;

public abstract partial class SharedReagentGrinderSystem
{
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;
    [Dependency] private SharedHandsSystem _fishDumpHands = default!;
    [Dependency] private SharedStorageSystem _fishDumpStorage = default!;

    /// <summary>
    /// Проверяет галочку экспериментальных QoL-параметров у игрока.
    /// </summary>
    public bool IsFishExperimentalQolEnabled(EntityUid user)
    {
        return _fishQol.IsEnabled(user);
    }

    [SubscribeLocalEvent]
    private void OnFishGetDumpableVerb(Entity<ReagentGrinderComponent> ent, ref GetDumpableVerbEvent args)
    {
        if (!_fishQol.IsEnabled(args.User))
            return;

        args.Verb = Loc.GetString("fish-dump-grinder-verb", ("machine", ent.Owner));
    }

    [SubscribeLocalEvent]
    private void OnFishDump(Entity<ReagentGrinderComponent> ent, ref DumpEvent args)
    {
        if (args.Handled || !_fishQol.IsEnabled(args.User))
            return;

        args.Handled = true;
        args.PlaySound = true;

        if (IsActive(ent.AsNullable()))
        {
            _popupSystem.PopupEntity(Loc.GetString("fish-dump-grinder-nothing"), ent, args.User);
            return;
        }

        var moved = 0;
        var leftover = 0;
        foreach (var item in args.DumpQueue.ToArray())
        {
            if (TerminatingOrDeleted(item)
                || !HasComp<ExtractableComponent>(item)
                || HasComp<UnremoveableComponent>(item))
            {
                leftover++;
                continue;
            }

            if (ent.Comp.InputContainer.ContainedEntities.Count >= ent.Comp.StorageMaxEntities)
            {
                leftover++;
                continue;
            }

            if (_containerSystem.Insert(item, ent.Comp.InputContainer))
                moved++;
            else
                leftover++;
        }

        if (moved > 0)
        {
            _popupSystem.PopupEntity(
                Loc.GetString("fish-dump-grinder-result", ("moved", moved), ("left", leftover)),
                ent,
                args.User);

            if (ent.Comp.AutoMode != GrinderAutoMode.Off)
            {
                var program = ent.Comp.AutoMode == GrinderAutoMode.Grind ? GrinderProgram.Grind : GrinderProgram.Juice;
                StartGrinder(ent, program);
            }

            return;
        }

        _popupSystem.PopupEntity(Loc.GetString("fish-dump-grinder-nothing"), ent, args.User);
    }

    /// <summary>
    /// Возвращает содержимое камеры в сумку в руке. Если сумки нет или места нет, предметы остаются для обычного выброса.
    /// </summary>
    public bool TryStowGrinderChamber(Entity<ReagentGrinderComponent> ent, EntityUid user)
    {
        if (!_fishQol.IsEnabled(user))
            return false;

        var moved = 0;
        foreach (var item in ent.Comp.InputContainer.ContainedEntities.ToArray())
        {
            if (TryStowFishItemIntoHeldStorage(user, item, ent.Comp.InputContainer))
                moved++;
        }

        if (moved <= 0)
            return false;

        _popupSystem.PopupEntity(Loc.GetString("fish-stow-grinder-result", ("moved", moved)), ent, user);
        return ent.Comp.InputContainer.ContainedEntities.Count == 0;
    }

    /// <summary>
    /// Кладёт предмет во все сумки в руках, пока он не уйдёт из исходного контейнера целиком.
    /// </summary>
    private bool TryStowFishItemIntoHeldStorage(EntityUid user, EntityUid item, Robust.Shared.Containers.BaseContainer source)
    {
        foreach (var held in _fishDumpHands.EnumerateHeld(user))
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
