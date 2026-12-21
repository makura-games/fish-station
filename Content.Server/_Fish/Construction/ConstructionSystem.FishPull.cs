using Content.Server.Construction;
using Content.Shared.Construction.Steps;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Storage;

// ReSharper disable once CheckNamespace
namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    /// <summary>
    /// Ищет материал шага в руках, экипировке и сумках игрока. Предметы на полу не учитываются.
    /// </summary>
    private bool TryFindConstructionMaterial(
        EntityUid user,
        MaterialConstructionGraphStep step,
        out EntityUid material)
    {
        material = default;

        foreach (var candidate in EnumerateFishConstructionMaterials(user))
        {
            if (HasComp<UnremoveableComponent>(candidate))
                continue;

            if (!step.EntityValid(candidate, EntityManager, Factory))
                continue;

            material = candidate;
            return true;
        }

        return false;
    }

    private IEnumerable<EntityUid> EnumerateFishConstructionMaterials(EntityUid user)
    {
        foreach (var held in _handsSystem.EnumerateHeld(user))
        {
            yield return held;

            if (TryComp<StorageComponent>(held, out var heldStorage))
            {
                foreach (var stored in EnumerateFishConstructionStorage(heldStorage))
                    yield return stored;
            }
        }

        if (!_inventorySystem.TryGetContainerSlotEnumerator(user, out var enumerator))
            yield break;

        while (enumerator.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } equipped)
                continue;

            yield return equipped;

            if (!TryComp<StorageComponent>(equipped, out var storage))
                continue;

            foreach (var stored in EnumerateFishConstructionStorage(storage))
                yield return stored;
        }
    }

    private IEnumerable<EntityUid> EnumerateFishConstructionStorage(StorageComponent storage, int nestedLevels = 1)
    {
        foreach (var stored in storage.Container.ContainedEntities)
        {
            yield return stored;

            if (nestedLevels <= 0 || !TryComp<StorageComponent>(stored, out var nested))
                continue;

            foreach (var nestedStored in EnumerateFishConstructionStorage(nested, nestedLevels - 1))
                yield return nestedStored;
        }
    }
}
