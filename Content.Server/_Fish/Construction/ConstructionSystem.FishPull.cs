using Content.Server.Construction;
using Content.Shared.Construction.Steps;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Robust.Shared.Containers;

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

    /// <summary>
    /// Проверяет, что выбранный материал всё ещё лежит в руках, экипировке или доступной сумке.
    /// </summary>
    private bool IsFishConstructionMaterialAvailable(EntityUid user, EntityUid material)
    {
        if (TerminatingOrDeleted(material))
            return false;

        if (_handsSystem.IsHolding(user, material))
            return true;

        var current = material;
        while (_container.TryGetContainingContainer(current, out var container))
        {
            var owner = container.Owner;
            if (HasComp<StorageComponent>(owner) && !CanAccessFishConstructionStorage(user, owner))
                return false;

            if (owner == user)
                return true;

            current = owner;
        }

        return false;
    }

    private IEnumerable<EntityUid> EnumerateFishConstructionMaterials(EntityUid user)
    {
        foreach (var held in _handsSystem.EnumerateHeld(user))
        {
            yield return held;

            if (TryComp<StorageComponent>(held, out var heldStorage) &&
                CanAccessFishConstructionStorage(user, held))
            {
                foreach (var stored in EnumerateFishConstructionStorage(user, heldStorage))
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

            if (!TryComp<StorageComponent>(equipped, out var storage) ||
                !CanAccessFishConstructionStorage(user, equipped))
                continue;

            foreach (var stored in EnumerateFishConstructionStorage(user, storage))
                yield return stored;
        }
    }

    private IEnumerable<EntityUid> EnumerateFishConstructionStorage(
        EntityUid user,
        StorageComponent storage,
        int nestedLevels = 1)
    {
        foreach (var stored in storage.Container.ContainedEntities)
        {
            yield return stored;

            if (nestedLevels <= 0 ||
                !TryComp<StorageComponent>(stored, out var nested) ||
                !CanAccessFishConstructionStorage(user, stored))
                continue;

            foreach (var nestedStored in EnumerateFishConstructionStorage(user, nested, nestedLevels - 1))
                yield return nestedStored;
        }
    }

    /// <summary>
    /// Повторяет штатный запрет доступа к хранилищу, включая замок.
    /// </summary>
    private bool CanAccessFishConstructionStorage(EntityUid user, EntityUid storage)
    {
        if (HasComp<BypassInteractionChecksComponent>(user))
            return true;

        var ev = new StorageInteractAttemptEvent(true);
        RaiseLocalEvent(storage, ref ev);
        return !ev.Cancelled;
    }
}
