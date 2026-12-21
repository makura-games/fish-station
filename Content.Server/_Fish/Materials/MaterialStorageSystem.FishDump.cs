using Content.Server.Power.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Materials;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Server.Materials;

public sealed partial class MaterialStorageSystem
{
    [Dependency] private SharedHandsSystem _fishDumpHands = default!;
    [Dependency] private SharedStorageSystem _fishDumpStorage = default!;

    protected override bool HasMaterialInsertPower(EntityUid receiver)
    {
        return !TryComp<ApcPowerReceiverComponent>(receiver, out var power) || power.Powered;
    }

    /// <summary>
    /// Кладёт выданный материал в сумку в руке. Если места нет, предмет остаётся для обычного выброса.
    /// </summary>
    private bool TryInsertEjectedMaterialIntoHeldStorage(EntityUid user, EntityUid material)
    {
        foreach (var held in _fishDumpHands.EnumerateHeld(user))
        {
            if (!TryComp<StorageComponent>(held, out var storage))
                continue;

            if (_fishDumpStorage.Insert(held, material, out _, user: user, storageComp: storage, playSound: false))
                return true;
        }

        return false;
    }
}
