using System.Linq;
using Content.Shared._Fish.Qol;
using Content.Shared.Interaction;
using Content.Shared.Storage.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Storage.EntitySystems;

/// <summary>
/// Если сумку нельзя положить в другое хранилище, переносит подходящее содержимое.
/// Сама сумка при этом остаётся у игрока.
/// </summary>
public abstract partial class SharedStorageSystem
{
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;

    /// <summary>
    /// Переносит содержимое dumpable-сумки, если сама сумка в целевое хранилище не помещается.
    /// </summary>
    private bool TryTransferDumpableContents(Entity<StorageComponent> target, InteractUsingEvent args)
    {
        if (!_fishQol.IsEnabled(args.User) || args.Used == target.Owner)
            return false;

        if (!HasComp<DumpableComponent>(args.Used) || !TryComp<StorageComponent>(args.Used, out var source))
            return false;

        // Если сумка сама помещается, оставляем обычную вставку сумки.
        if (CanInsert(target, args.Used, out _, target.Comp))
            return false;

        var moved = 0;
        var leftover = 0;
        foreach (var item in source.Container.ContainedEntities.ToArray())
        {
            if (Insert(target, item, out _, user: args.User, storageComp: target.Comp, playSound: false))
            {
                moved++;
                // Частичное объединение оставляет остаток стека в исходной сумке.
                if (!TerminatingOrDeleted(item) && source.Container.Contains(item))
                    leftover++;
            }
            else
                leftover++;
        }

        if (moved <= 0)
            return false;

        _popupSystem.PopupEntity(
            Loc.GetString("fish-dump-storage-result", ("moved", moved), ("left", leftover)),
            target,
            args.User);
        return true;
    }
}
