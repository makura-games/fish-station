using Content.Server.Power.Components;
using Content.Shared._Fish.Qol;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Server.Materials;

public sealed partial class MaterialStorageSystem
{
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;
    [Dependency] private SharedHandsSystem _fishDumpHands = default!;
    [Dependency] private SharedInteractionSystem _fishDumpInteraction = default!;
    [Dependency] private SharedStorageSystem _fishDumpStorage = default!;

    protected override bool HasMaterialInsertPower(EntityUid receiver)
    {
        return !TryComp<ApcPowerReceiverComponent>(receiver, out var power) || power.Powered;
    }

    protected override void NotifyPartialMaterialInsert(
        EntityUid user,
        EntityUid toInsert,
        Entity<MaterialStorageComponent> machine,
        int unitsMoved)
    {
        _audio.PlayPvs(machine.Comp.InsertingSound, machine);
        _adminLogger.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(user):player} inserted {unitsMoved} {ToPrettyString(toInsert):inserted} into {ToPrettyString(machine.Owner):receiver}");
    }

    /// <summary>
    /// Кладёт выданный материал в сумку в руке. Если места нет, предмет остаётся для обычного выброса.
    /// </summary>
    private bool TryInsertEjectedMaterialIntoHeldStorage(EntityUid user, EntityUid machine, EntityUid material)
    {
        if (!_fishQol.IsEnabled(user))
            return false;

        // Сумка получает листы только рядом с доступной машиной.
        if (!_fishDumpInteraction.InRangeUnobstructed(user, machine))
            return false;

        foreach (var held in _fishDumpHands.EnumerateHeld(user))
        {
            if (!TryComp<StorageComponent>(held, out var storage))
                continue;

            _fishDumpStorage.Insert(held, material, out _, user: user, storageComp: storage, playSound: false);

            if (TerminatingOrDeleted(material) || storage.Container.Contains(material))
                return true;
        }

        return false;
    }
}
