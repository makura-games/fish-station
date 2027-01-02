using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Shared._Fish.Storage;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Fish.Storage;

[TestFixture]
public sealed class FishItemPriorityTest : GameTest
{
    /// <summary>
    /// Звёздочка ставится и снимается, а клиент получает то же состояние.
    /// </summary>
    [Test]
    public async Task TogglePriority_SyncsToClient()
    {
        var server = Pair.Server;
        var client = Pair.Client;
        var map = await Pair.CreateTestMap();

        EntityUid user = default;
        EntityUid item = default;
        EntityUid? previous = null;
        var starred = false;
        var unstarred = false;

        await server.WaitPost(() =>
        {
            previous = Pair.Player!.AttachedEntity;
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            item = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(Pair.Player, user);
        });

        await Pair.RunUntilSynced();

        await server.WaitPost(() =>
        {
            starred = server.EntMan.System<FishItemPrioritySystem>().TryTogglePriority(user, item);
        });

        await Pair.RunUntilSynced();

        await server.WaitAssertion(() =>
        {
            var priority = server.EntMan.System<FishItemPrioritySystem>();
            Assert.That(starred, Is.True);
            Assert.That(priority.IsPriority(user, item), Is.True);
        });

        await client.WaitAssertion(() =>
        {
            var priority = client.EntMan.System<FishItemPrioritySystem>();
            var clientUser = client.EntMan.GetEntity(server.EntMan.GetNetEntity(user));
            var clientItem = client.EntMan.GetEntity(server.EntMan.GetNetEntity(item));
            Assert.That(priority.IsPriority(clientUser, clientItem), Is.True);
        });

        await server.WaitPost(() =>
        {
            unstarred = server.EntMan.System<FishItemPrioritySystem>().TryTogglePriority(user, item);
        });

        await Pair.RunUntilSynced();

        await server.WaitAssertion(() =>
        {
            Assert.That(unstarred, Is.True);
            Assert.That(server.EntMan.System<FishItemPrioritySystem>().IsPriority(user, item), Is.False);
        });

        await client.WaitAssertion(() =>
        {
            var priority = client.EntMan.System<FishItemPrioritySystem>();
            var clientUser = client.EntMan.GetEntity(server.EntMan.GetNetEntity(user));
            var clientItem = client.EntMan.GetEntity(server.EntMan.GetNetEntity(item));
            Assert.That(priority.IsPriority(clientUser, clientItem), Is.False);
        });

        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(Pair.Player!, previous);
        });
    }

    /// <summary>
    /// Обычный предмет не вытесняет приоритетный из заполненного рюкзака.
    /// </summary>
    [Test]
    public async Task FullBackpack_NormalItemDoesNotDisplacePriority()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();

        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid starred = default;
        EntityUid incoming = default;
        var equipped = false;
        var starredInserted = false;
        var toggled = false;
        var inserted = true;
        var starredInside = false;

        await server.WaitPost(() =>
        {
            var priority = server.EntMan.System<FishItemPrioritySystem>();
            var storage = server.EntMan.System<SharedStorageSystem>();
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            backpack = server.EntMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            equipped = server.EntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);

            starred = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            starredInserted = storage.Insert(backpack, starred, out _, user: user);
            toggled = priority.TryTogglePriority(user, starred);

            FillBackpack(server.EntMan, storage, backpack, user);

            incoming = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            inserted = storage.Insert(backpack, incoming, out _, user: user);
            starredInside = server.EntMan.System<SharedContainerSystem>()
                .TryGetContainingContainer(starred, out var container) && container.Owner == backpack;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            Assert.That(starredInserted, Is.True);
            Assert.That(toggled, Is.True);
            Assert.That(inserted, Is.False);
            Assert.That(starredInside, Is.True);
            Assert.That(server.EntMan.EntityExists(incoming), Is.True);
            Assert.That(server.EntMan.System<FishItemPrioritySystem>().IsPriority(user, starred), Is.True);
        });
    }

    /// <summary>
    /// Приоритетный предмет занимает место обычного, а несколько звёздочек сохраняются вместе.
    /// </summary>
    [Test]
    public async Task FullBackpack_PriorityItemDisplacesNormalAndKeepsOtherStars()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();

        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid firstStar = default;
        EntityUid secondStar = default;
        EntityUid incoming = default;
        var equipped = false;
        var inserted = false;
        var firstInside = false;
        var secondInside = false;
        var incomingInside = false;
        var displacedExists = false;

        await server.WaitPost(() =>
        {
            var priority = server.EntMan.System<FishItemPrioritySystem>();
            var storage = server.EntMan.System<SharedStorageSystem>();
            var containers = server.EntMan.System<SharedContainerSystem>();

            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            backpack = server.EntMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            equipped = server.EntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);

            firstStar = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            secondStar = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            storage.Insert(backpack, firstStar, out _, user: user);
            storage.Insert(backpack, secondStar, out _, user: user);
            priority.TryTogglePriority(user, firstStar);
            priority.TryTogglePriority(user, secondStar);

            FillBackpack(server.EntMan, storage, backpack, user);
            var before = new HashSet<EntityUid>(server.EntMan.GetComponent<StorageComponent>(backpack).Container.ContainedEntities);

            incoming = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            priority.TryTogglePriority(user, incoming);
            inserted = storage.Insert(backpack, incoming, out _, user: user);

            firstInside = containers.TryGetContainingContainer(firstStar, out var firstContainer) && firstContainer.Owner == backpack;
            secondInside = containers.TryGetContainingContainer(secondStar, out var secondContainer) && secondContainer.Owner == backpack;
            incomingInside = containers.TryGetContainingContainer(incoming, out var incomingContainer) && incomingContainer.Owner == backpack;

            foreach (var contained in before)
            {
                if (contained == firstStar || contained == secondStar)
                    continue;

                if (server.EntMan.EntityExists(contained)
                    && (!containers.TryGetContainingContainer(contained, out var stillInside) || stillInside.Owner != backpack))
                {
                    displacedExists = true;
                    break;
                }
            }
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            Assert.That(inserted, Is.True);
            Assert.That(firstInside, Is.True);
            Assert.That(secondInside, Is.True);
            Assert.That(incomingInside, Is.True);
            Assert.That(displacedExists, Is.True);
            Assert.That(server.EntMan.System<FishItemPrioritySystem>().IsPriority(user, firstStar), Is.True);
            Assert.That(server.EntMan.System<FishItemPrioritySystem>().IsPriority(user, secondStar), Is.True);
        });
    }

    /// <summary>
    /// Перемещение между рюкзаком и рукой сохраняет звёздочку, удаление и передача другому игроку её не ломают.
    /// </summary>
    [Test]
    public async Task Priority_SurvivesMoveAndClearsOnDeleteOrTransfer()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();

        EntityUid user = default;
        EntityUid other = default;
        EntityUid backpack = default;
        EntityUid item = default;
        EntityUid doomed = default;
        var equipped = false;
        var inserted = false;
        var toggled = false;
        var removed = false;
        var movedToHand = false;
        var stillStarredInHand = false;
        var doomedToggled = false;
        var deletedCleared = false;
        var dropped = false;
        var otherPicked = false;
        var otherHasStar = true;
        var farToggle = true;

        await server.WaitPost(() =>
        {
            var priority = server.EntMan.System<FishItemPrioritySystem>();
            var storage = server.EntMan.System<SharedStorageSystem>();
            var hands = server.EntMan.System<SharedHandsSystem>();
            var containers = server.EntMan.System<SharedContainerSystem>();

            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            other = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            backpack = server.EntMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            equipped = server.EntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);

            item = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            inserted = storage.Insert(backpack, item, out _, user: user);
            toggled = priority.TryTogglePriority(user, item);

            removed = containers.TryGetContainingContainer(item, out var container)
                && containers.Remove(item, container);
            movedToHand = hands.TryPickupAnyHand(user, item);
            stillStarredInHand = priority.IsPriority(user, item);

            doomed = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            doomedToggled = priority.TryTogglePriority(user, doomed);
            server.EntMan.DeleteEntity(doomed);
            deletedCleared = !priority.IsPriority(user, doomed);

            dropped = hands.TryDrop(user, item);
            otherPicked = hands.TryPickupAnyHand(other, item);
            otherHasStar = priority.IsPriority(other, item);

            var far = server.EntMan.SpawnEntity("Crowbar", new MapCoordinates(1000, 1000, map.MapId));
            farToggle = priority.TryTogglePriority(user, far);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            Assert.That(inserted, Is.True);
            Assert.That(toggled, Is.True);
            Assert.That(removed, Is.True);
            Assert.That(movedToHand, Is.True);
            Assert.That(stillStarredInHand, Is.True);
            Assert.That(doomedToggled, Is.True);
            Assert.That(deletedCleared, Is.True);
            Assert.That(dropped, Is.True);
            Assert.That(otherPicked, Is.True);
            Assert.That(otherHasStar, Is.False);
            Assert.That(farToggle, Is.False);
            Assert.That(server.EntMan.System<FishItemPrioritySystem>().IsPriority(user, item), Is.True);
        });
    }

    /// <summary>
    /// Вставка в уже выбранную клетку не выкладывает обычный предмет из заполненного рюкзака.
    /// </summary>
    [Test]
    public async Task InsertAt_ReservedLocationDoesNotEvict()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();

        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid removed = default;
        EntityUid incoming = default;
        var equipped = false;
        var removedOk = false;
        var foundLocation = false;
        var inserted = false;
        var incomingInside = false;
        var countBefore = 0;
        var countAfter = 0;
        ItemStorageLocation location = default;

        await server.WaitPost(() =>
        {
            var priority = server.EntMan.System<FishItemPrioritySystem>();
            var storage = server.EntMan.System<SharedStorageSystem>();
            var containers = server.EntMan.System<SharedContainerSystem>();

            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            backpack = server.EntMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            equipped = server.EntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);

            FillBackpack(server.EntMan, storage, backpack, user);
            var storageComp = server.EntMan.GetComponent<StorageComponent>(backpack);
            removed = storageComp.Container.ContainedEntities[0];
            removedOk = containers.Remove(removed, storageComp.Container);

            incoming = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            priority.TryTogglePriority(user, incoming);
            foundLocation = storage.TryGetAvailableGridSpace((backpack, storageComp), (incoming, null), out var found);
            if (found is { } free)
                location = free;

            countBefore = storageComp.Container.ContainedEntities.Count;
            inserted = foundLocation && storage.InsertAt((backpack, storageComp), (incoming, null), location, out _, user: user);
            incomingInside = containers.TryGetContainingContainer(incoming, out var container) && container.Owner == backpack;
            countAfter = storageComp.Container.ContainedEntities.Count;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            Assert.That(removedOk, Is.True);
            Assert.That(foundLocation, Is.True);
            Assert.That(inserted, Is.True);
            Assert.That(incomingInside, Is.True);
            Assert.That(countAfter, Is.EqualTo(countBefore + 1));
            Assert.That(server.EntMan.System<FishItemPrioritySystem>().IsPriority(user, incoming), Is.True);
        });
    }

    /// <summary>
    /// Помеченный предмет внутри обычной сумки не выпадает вместе с ней из заполненного рюкзака.
    /// </summary>
    [Test]
    public async Task FullBackpack_NestedPriorityStaysInsideBag()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();

        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid bag = default;
        EntityUid starred = default;
        EntityUid incoming = default;
        var equipped = false;
        var bagInserted = false;
        var starredInserted = false;
        var toggled = false;
        var inserted = false;
        var bagInside = false;
        var starredInside = false;

        await server.WaitPost(() =>
        {
            var priority = server.EntMan.System<FishItemPrioritySystem>();
            var storage = server.EntMan.System<SharedStorageSystem>();
            var containers = server.EntMan.System<SharedContainerSystem>();

            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            backpack = server.EntMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            equipped = server.EntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);

            bag = server.EntMan.SpawnEntity("Medkit", map.GridCoords);
            bagInserted = storage.Insert(backpack, bag, out _, user: user);
            starred = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            starredInserted = storage.Insert(bag, starred, out _, user: user);
            toggled = priority.TryTogglePriority(user, starred);

            FillBackpack(server.EntMan, storage, backpack, user);

            incoming = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            priority.TryTogglePriority(user, incoming);
            inserted = storage.Insert(backpack, incoming, out _, user: user);

            bagInside = containers.TryGetContainingContainer(bag, out var bagContainer) && bagContainer.Owner == backpack;
            starredInside = containers.TryGetContainingContainer(starred, out var starredContainer) && starredContainer.Owner == bag;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            Assert.That(bagInserted, Is.True);
            Assert.That(starredInserted, Is.True);
            Assert.That(toggled, Is.True);
            Assert.That(inserted, Is.True);
            Assert.That(bagInside, Is.True);
            Assert.That(starredInside, Is.True);
            Assert.That(server.EntMan.System<FishItemPrioritySystem>().IsPriority(user, starred), Is.True);
        });
    }

    /// <summary>
    /// Помеченная батарея в слоте устройства не выпадает вместе с ним из заполненного рюкзака.
    /// </summary>
    [Test]
    public async Task FullBackpack_SlottedPriorityStaysInsideDevice()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();

        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid device = default;
        EntityUid cell = default;
        EntityUid incoming = default;
        EntityUid? ejected = null;
        var equipped = false;
        var ejectedOk = false;
        var cellInserted = false;
        var toggled = false;
        var deviceInserted = false;
        var inserted = false;
        var deviceInside = false;
        var cellInside = false;

        await server.WaitPost(() =>
        {
            var priority = server.EntMan.System<FishItemPrioritySystem>();
            var storage = server.EntMan.System<SharedStorageSystem>();
            var containers = server.EntMan.System<SharedContainerSystem>();
            var slots = server.EntMan.System<ItemSlotsSystem>();

            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            backpack = server.EntMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            equipped = server.EntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);

            device = server.EntMan.SpawnEntity("Ecronizer", map.GridCoords);
            ejectedOk = slots.TryEject(device, "cell_slot", user, out ejected);
            cell = server.EntMan.SpawnEntity("PowerCellMedium", map.GridCoords);
            toggled = priority.TryTogglePriority(user, cell);
            cellInserted = slots.TryInsert(device, "cell_slot", cell, user);
            deviceInserted = storage.Insert(backpack, device, out _, user: user);

            FillBackpack(server.EntMan, storage, backpack, user);

            incoming = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            priority.TryTogglePriority(user, incoming);
            inserted = storage.Insert(backpack, incoming, out _, user: user);

            deviceInside = containers.TryGetContainingContainer(device, out var deviceContainer) && deviceContainer.Owner == backpack;
            cellInside = containers.TryGetContainingContainer(cell, out var cellContainer) && cellContainer.Owner == device;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            Assert.That(ejectedOk, Is.True);
            Assert.That(ejected, Is.Not.Null);
            Assert.That(toggled, Is.True);
            Assert.That(cellInserted, Is.True);
            Assert.That(deviceInserted, Is.True);
            Assert.That(inserted, Is.True);
            Assert.That(deviceInside, Is.True);
            Assert.That(cellInside, Is.True);
            Assert.That(server.EntMan.System<FishItemPrioritySystem>().IsPriority(user, cell), Is.True);
        });
    }

    /// <summary>
    /// Без звёздочек заполненный рюкзак по-прежнему отказывает во вставке.
    /// </summary>
    [Test]
    public async Task FullBackpack_WithoutPriorityRejectsInsert()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();

        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid incoming = default;
        var equipped = false;
        var inserted = true;
        var countBefore = 0;
        var countAfter = 0;

        await server.WaitPost(() =>
        {
            var storage = server.EntMan.System<SharedStorageSystem>();
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            backpack = server.EntMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            equipped = server.EntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);

            FillBackpack(server.EntMan, storage, backpack, user);
            countBefore = server.EntMan.GetComponent<StorageComponent>(backpack).Container.ContainedEntities.Count;

            incoming = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
            inserted = storage.Insert(backpack, incoming, out _, user: user);
            countAfter = server.EntMan.GetComponent<StorageComponent>(backpack).Container.ContainedEntities.Count;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(equipped, Is.True);
            Assert.That(inserted, Is.False);
            Assert.That(countAfter, Is.EqualTo(countBefore));
            Assert.That(server.EntMan.EntityExists(incoming), Is.True);
        });
    }

    /// <summary>
    /// Площадь предмета с включительными границами Box2i больше нуля даже для узкой формы.
    /// </summary>
    [Test]
    public async Task ItemShape_InclusiveBoundsHavePositiveArea()
    {
        var server = Pair.Server;
        var map = await Pair.CreateTestMap();
        EntityUid crowbar = default;
        var area = 0;

        await server.WaitPost(() =>
        {
            crowbar = server.EntMan.SpawnEntity("Crowbar", map.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            var item = server.EntMan.GetComponent<ItemComponent>(crowbar);
            var shape = server.EntMan.System<SharedItemSystem>().GetItemShape((crowbar, item));
            var naive = 0;
            foreach (var box in shape)
            {
                naive += box.Width * box.Height;
            }

            area = shape.GetArea();
            Assert.That(naive, Is.EqualTo(0));
            Assert.That(area, Is.GreaterThan(naive));
        });
    }

    private static void FillBackpack(IEntityManager entMan, SharedStorageSystem storage, EntityUid backpack, EntityUid user)
    {
        for (var i = 0; i < 64; i++)
        {
            var filler = entMan.SpawnEntity("Crowbar", Transform(entMan, user));
            if (!storage.Insert(backpack, filler, out _, user: user))
            {
                entMan.DeleteEntity(filler);
                break;
            }
        }
    }

    private static EntityCoordinates Transform(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<TransformComponent>(uid).Coordinates;
    }
}
