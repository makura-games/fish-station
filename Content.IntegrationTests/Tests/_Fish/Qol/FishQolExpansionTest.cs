using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client.Options.UI;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Construction.Components;
using Content.Server.Kitchen.Components;
using Content.Server.Kitchen.EntitySystems;
using Content.Server.Materials;
using Content.Server.Power.Components;
using Content.Shared.Construction;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using Content.Shared.Kitchen.EntitySystems;
using Content.Shared.Lathe;
using Content.Shared.Lock;
using Content.Shared.Materials;
using Content.Shared.Power;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Fish.Qol;

/// <summary>
/// Проверяет массовые действия Fish QoL: выгрузку сумок, частичную загрузку и связанные переносы.
/// </summary>
[TestFixture]
public sealed class FishQolExpansionTest : GameTest
{
    private EntityUid? _qolPreviousAttachment;

    [SetUp]
    public async Task EnableExperimentalQol()
    {
        await OverrideCVar(Side.Client, FishCVars.ExperimentalQol, true);
    }

    [TearDown]
    public async Task RestoreQolAttachment()
    {
        if (_qolPreviousAttachment is not { } previous)
            return;

        await Server.WaitPost(() =>
        {
            if (Pair.Player != null)
                Server.PlayerMan.SetAttachedEntity(Pair.Player, previous);
        });
        _qolPreviousAttachment = null;
    }

    private void AttachQolUser(EntityUid user)
    {
        _qolPreviousAttachment ??= Pair.Player!.AttachedEntity;
        Server.PlayerMan.SetAttachedEntity(Pair.Player, user);
    }

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: FishQolLimitedOreProcessor
  parent: OreProcessor
  suffix: Fish
  components:
  - type: MaterialStorage
    ignoreColor: true
    storageLimit: 250
    whitelist:
      tags:
      - Ore

- type: entity
  id: FishQolOversizedCrateItem
  parent: BaseItem
  name: oversized crate item
  suffix: Fish
  components:
  - type: Item
    size: Huge
  - type: Physics
    bodyType: Dynamic
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-1,-1,1,1""
";

    /// <summary>
    /// Сумка руды выгружается в процессор одним действием, а повторная выгрузка ничего не дублирует.
    /// </summary>
    [Test]
    public async Task OreBagDump_InsertsOreAndLeavesBag()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid processor = default;
        EntityUid ore = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("OreBag", map.GridCoords);
            processor = SSpawnAtPosition("OreProcessor", map.GridCoords);
            ore = SSpawnAtPosition("SteelOre1", map.GridCoords);
            MakePowered(processor);

            var storage = SEntMan.System<SharedStorageSystem>();
            storage.Insert(bag, ore, out _, user: user);
            Dump(bag, processor, user);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var materials = SEntMan.System<SharedMaterialStorageSystem>();
            Assert.That(materials.GetMaterialAmount(processor, "RawIron"), Is.EqualTo(100));
            Assert.That(SEntMan.Deleted(ore), Is.True);
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.Empty);
            Assert.That(SEntMan.EntityExists(bag), Is.True);
        });

        await Server.WaitPost(() => Dump(bag, processor, user));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(processor, "RawIron"), Is.EqualTo(100));
        });
    }

    /// <summary>
    /// Неподходящий предмет остаётся в сумке, руда уходит в процессор.
    /// </summary>
    [Test]
    public async Task OreProcessorDump_LeavesIncompatibleItems()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid processor = default;
        EntityUid ore = default;
        EntityUid crowbar = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            processor = SSpawnAtPosition("OreProcessor", map.GridCoords);
            ore = SSpawnAtPosition("SteelOre1", map.GridCoords);
            crowbar = SSpawnAtPosition("Crowbar", map.GridCoords);
            MakePowered(processor);

            var storage = SEntMan.System<SharedStorageSystem>();
            storage.Insert(bag, ore, out _, user: user);
            storage.Insert(bag, crowbar, out _, user: user);
            Dump(bag, processor, user);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var contained = SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities;
            Assert.That(SEntMan.Deleted(ore), Is.True);
            Assert.That(contained, Does.Contain(crowbar));
            Assert.That(SEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(processor, "RawIron"), Is.EqualTo(100));
        });
    }

    /// <summary>
    /// Если весь стек не помещается, процессор забирает только доступную часть.
    /// </summary>
    [Test]
    public async Task OreProcessorDump_PartialStackWhenStorageLimited()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid processor = default;
        EntityUid ore = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("OreBag", map.GridCoords);
            processor = SSpawnAtPosition("FishQolLimitedOreProcessor", map.GridCoords);
            ore = SSpawnAtPosition("SteelOre", map.GridCoords);
            MakePowered(processor);
            SEntMan.System<SharedStackSystem>().SetCount(ore, 5);

            var storage = SEntMan.System<SharedStorageSystem>();
            storage.Insert(bag, ore, out _, user: user);
            Dump(bag, processor, user);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ore), Is.True);
            Assert.That(SEntMan.System<SharedStackSystem>().GetCount(ore), Is.EqualTo(3));
            Assert.That(SEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(processor, "RawIron"), Is.EqualTo(200));
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Does.Contain(ore));
        });
    }

    /// <summary>
    /// Без питания процессор не забирает руду из сумки.
    /// </summary>
    [Test]
    public async Task OreProcessorDump_UnpoweredKeepsOre()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid processor = default;
        EntityUid ore = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("OreBag", map.GridCoords);
            processor = SSpawnAtPosition("OreProcessor", map.GridCoords);
            ore = SSpawnAtPosition("SteelOre1", map.GridCoords);
            SEntMan.GetComponent<ApcPowerReceiverComponent>(processor).Powered = false;
            SEntMan.GetComponent<ApcPowerReceiverComponent>(processor).NeedsPower = true;

            var storage = SEntMan.System<SharedStorageSystem>();
            storage.Insert(bag, ore, out _, user: user);
            Dump(bag, processor, user);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ore), Is.True);
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Does.Contain(ore));
            Assert.That(SEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(processor, "RawIron"), Is.EqualTo(0));
        });
    }

    /// <summary>
    /// После выгрузки клиент видит то же количество материала, что и сервер.
    /// </summary>
    [Test]
    public async Task OreBagDump_SyncsMaterialAmountToClient()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid processor = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("OreBag", map.GridCoords);
            processor = SSpawnAtPosition("OreProcessor", map.GridCoords);
            var ore = SSpawnAtPosition("SteelOre1", map.GridCoords);
            MakePowered(processor);
            SEntMan.System<SharedStorageSystem>().Insert(bag, ore, out _, user: user);
            Dump(bag, processor, user);
        });

        await RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var clientProcessor = CEntMan.GetEntity(SEntMan.GetNetEntity(processor));
            Assert.That(CEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(clientProcessor, "RawIron"), Is.EqualTo(100));
        });
    }

    /// <summary>
    /// Сумка с мусором выгружается во включённый рециклер.
    /// </summary>
    [Test]
    public async Task RecyclerDump_ReclaimsTrashFromBag()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid recycler = default;
        EntityUid peel = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("TrashBag", map.GridCoords);
            recycler = SSpawnAtPosition("Recycler", map.GridCoords);
            peel = SSpawnAtPosition("TrashBananaPeel", map.GridCoords);
            MakePowered(recycler);
            var reclaimer = SEntMan.System<SharedMaterialReclaimerSystem>();
            reclaimer.SetReclaimerEnabled(recycler, true);
            var powerChanged = new PowerChangedEvent(true, 0f);
            SEntMan.EventBus.RaiseLocalEvent(recycler, ref powerChanged);

            SEntMan.System<SharedStorageSystem>().Insert(bag, peel, out _, user: user);
            Dump(bag, recycler, user);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(peel), Is.True);
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.Empty);
        });
    }

    /// <summary>
    /// Растения из сумки попадают в измельчитель, посторонний предмет остаётся.
    /// </summary>
    [Test]
    public async Task GrinderDump_InsertsExtractableProduce()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid grinder = default;
        EntityUid wheat = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("PlantBag", map.GridCoords);
            grinder = SSpawnAtPosition("KitchenReagentGrinder", map.GridCoords);
            wheat = SSpawnAtPosition("WheatBushel", map.GridCoords);
            MakePowered(grinder);

            var storage = SEntMan.System<SharedStorageSystem>();
            storage.Insert(bag, wheat, out _, user: user);
            Dump(bag, grinder, user);
        });

        await Server.WaitAssertion(() =>
        {
            var chamber = SEntMan.GetComponent<ReagentGrinderComponent>(grinder).InputContainer.ContainedEntities;
            Assert.That(chamber, Does.Contain(wheat));
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.Empty);
        });
    }

    /// <summary>
    /// Микроволновка принимает еду из сумки и не кладёт саму сумку внутрь.
    /// </summary>
    [Test]
    public async Task MicrowaveDump_InsertsFoodWithoutBag()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid microwave = default;
        EntityUid wheat = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            microwave = SSpawnAtPosition("KitchenMicrowave", map.GridCoords);
            wheat = SSpawnAtPosition("WheatBushel", map.GridCoords);
            MakePowered(microwave);

            SEntMan.System<SharedStorageSystem>().Insert(bag, wheat, out _, user: user);
            Dump(bag, microwave, user);
        });

        await Server.WaitAssertion(() =>
        {
            var storage = SEntMan.GetComponent<MicrowaveComponent>(microwave).Storage.ContainedEntities;
            Assert.That(storage, Does.Contain(wheat));
            Assert.That(storage, Does.Not.Contain(bag));
            Assert.That(SEntMan.EntityExists(bag), Is.True);
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedContainerSystem>().Remove(wheat, SEntMan.GetComponent<MicrowaveComponent>(microwave).Storage);
        });
    }

    /// <summary>
    /// Экстрактор семян забирает урожай из сумки растений.
    /// </summary>
    [Test]
    public async Task SeedExtractorDump_ExtractsProduce()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid extractor = default;
        EntityUid wheat = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("PlantBag", map.GridCoords);
            extractor = SSpawnAtPosition("SeedExtractor", map.GridCoords);
            wheat = SSpawnAtPosition("WheatBushel", map.GridCoords);
            MakePowered(extractor);

            SEntMan.System<SharedStorageSystem>().Insert(bag, wheat, out _, user: user);
            Dump(bag, extractor, user);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(wheat), Is.True);
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.Empty);
        });
    }

    /// <summary>
    /// Если сумку нельзя положить в рюкзак, переносится её подходящее содержимое.
    /// </summary>
    [Test]
    public async Task StorageClick_TransfersBagContentsWhenBagDoesNotFit()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid backpack = default;
        EntityUid ore = default;
        var bagFits = true;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("OreBag", map.GridCoords);
            backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            ore = SSpawnAtPosition("SteelOre1", map.GridCoords);

            var storage = SEntMan.System<SharedStorageSystem>();
            storage.Insert(bag, ore, out _, user: user);
            bagFits = storage.CanInsert(backpack, bag, out _);

            var interact = new InteractUsingEvent(user, bag, backpack, SEntMan.GetComponent<TransformComponent>(backpack).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(backpack, interact);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(bagFits, Is.False);
            Assert.That(SEntMan.GetComponent<StorageComponent>(backpack).Container.ContainedEntities, Does.Contain(ore));
            Assert.That(SEntMan.EntityExists(bag), Is.True);
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.Empty);
        });
    }

    /// <summary>
    /// Открытый ящик принимает содержимое сумки внутрь, а не только на поверхность.
    /// </summary>
    [Test]
    public async Task OpenCrateDump_MovesBagContentsInside()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid crate = default;
        EntityUid ore = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("OreBag", map.GridCoords);
            crate = SSpawnAtPosition("CrateGenericSteel", map.GridCoords);
            ore = SSpawnAtPosition("SteelOre1", map.GridCoords);

            SEntMan.System<SharedStorageSystem>().Insert(bag, ore, out _, user: user);
            SEntMan.System<SharedEntityStorageSystem>().TryOpenStorage(user, crate);
            Dump(bag, crate, user);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.Empty);
            Assert.That(SEntMan.EntityExists(ore), Is.True);
        });

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedEntityStorageSystem>().TryCloseStorage(crate, user);
        });

        await Server.WaitAssertion(() =>
        {
            var crateStorage = SEntMan.GetComponent<EntityStorageComponent>(crate);
            Assert.That(crateStorage.Open, Is.False);
            Assert.That(crateStorage.Contents.ContainedEntities, Does.Contain(ore));
        });
    }

    /// <summary>
    /// Батарейку из открытого рюкзака можно вставить в фонарик в руке.
    /// </summary>
    [Test]
    public async Task ReverseSlotInsert_PutsStoredCellIntoHeldFlashlight()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid flashlight = default;
        EntityUid cell = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            flashlight = SSpawnAtPosition("FlashlightLantern", map.GridCoords);
            cell = SSpawnAtPosition("PowerCellMedium", map.GridCoords);

            SEntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);
            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, flashlight);

            var slots = SEntMan.System<ItemSlotsSystem>();
            slots.TryEject(flashlight, "cell_slot", user, out var starting);
            if (starting != null)
                SEntMan.DeleteEntity(starting.Value);

            SEntMan.System<SharedStorageSystem>().Insert(backpack, cell, out _, user: user);

            var interact = new InteractUsingEvent(user, flashlight, cell, SEntMan.GetComponent<TransformComponent>(cell).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(cell, interact);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<ItemSlotsSystem>().GetItemOrNull(flashlight, "cell_slot"), Is.EqualTo(cell));
            Assert.That(SEntMan.GetComponent<StorageComponent>(backpack).Container.ContainedEntities, Does.Not.Contain(cell));
        });
    }

    /// <summary>
    /// Батарейку с пола нельзя вставить в фонарик обратным кликом.
    /// </summary>
    [Test]
    public async Task ReverseSlotInsert_IgnoresCellOutsideStorage()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid flashlight = default;
        EntityUid cell = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            flashlight = SSpawnAtPosition("FlashlightLantern", map.GridCoords);
            cell = SSpawnAtPosition("PowerCellMedium", map.GridCoords);

            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, flashlight);

            var slots = SEntMan.System<ItemSlotsSystem>();
            slots.TryEject(flashlight, "cell_slot", user, out var starting);
            if (starting != null)
                SEntMan.DeleteEntity(starting.Value);

            var interact = new InteractUsingEvent(user, flashlight, cell, SEntMan.GetComponent<TransformComponent>(cell).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(cell, interact);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<ItemSlotsSystem>().GetItemOrNull(flashlight, "cell_slot"), Is.Null);
            Assert.That(SEntMan.Deleted(cell), Is.False);
        });
    }

    /// <summary>
    /// Из запертого хранилища батарейку нельзя выдернуть в фонарик.
    /// </summary>
    [Test]
    public async Task ReverseSlotInsert_IgnoresLockedStorage()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid lockbox = default;
        EntityUid flashlight = default;
        EntityUid cell = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            lockbox = SSpawnAtPosition("Lockbox", map.GridCoords);
            flashlight = SSpawnAtPosition("FlashlightLantern", map.GridCoords);
            cell = SSpawnAtPosition("PowerCellMedium", map.GridCoords);

            var locks = SEntMan.System<LockSystem>();
            locks.Unlock(lockbox, user);
            SEntMan.System<SharedStorageSystem>().Insert(lockbox, cell, out _, user: user);
            locks.Lock(lockbox, user);

            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, flashlight);
            var slots = SEntMan.System<ItemSlotsSystem>();
            slots.TryEject(flashlight, "cell_slot", user, out var starting);
            if (starting != null)
                SEntMan.DeleteEntity(starting.Value);

            var interact = new InteractUsingEvent(user, flashlight, cell, SEntMan.GetComponent<TransformComponent>(cell).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(cell, interact);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<ItemSlotsSystem>().GetItemOrNull(flashlight, "cell_slot"), Is.Null);
            Assert.That(SEntMan.GetComponent<StorageComponent>(lockbox).Container.ContainedEntities, Does.Contain(cell));
        });
    }

    /// <summary>
    /// Обесточенный процессор не принимает руду из сумки и не предсказывает вставку.
    /// </summary>
    [Test]
    public async Task OreBagDump_RejectsUnpoweredProcessor()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid processor = default;
        EntityUid ore = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("OreBag", map.GridCoords);
            processor = SSpawnAtPosition("OreProcessor", map.GridCoords);
            ore = SSpawnAtPosition("SteelOre1", map.GridCoords);

            SEntMan.System<SharedStorageSystem>().Insert(bag, ore, out _, user: user);
            Dump(bag, processor, user);
        });

        await RunUntilSynced();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(processor, "RawIron"), Is.EqualTo(0));
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Does.Contain(ore));
        });

        await Client.WaitAssertion(() =>
        {
            var clientProcessor = CEntMan.GetEntity(SEntMan.GetNetEntity(processor));
            var clientOre = CEntMan.GetEntity(SEntMan.GetNetEntity(ore));
            var clientBag = CEntMan.GetEntity(SEntMan.GetNetEntity(bag));
            Assert.That(CEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(clientProcessor, "RawIron"), Is.EqualTo(0));
            Assert.That(CEntMan.GetComponent<StorageComponent>(clientBag).Container.ContainedEntities, Does.Contain(clientOre));
        });
    }

    /// <summary>
    /// Выданные листы сначала попадают в сумку в руке.
    /// </summary>
    [Test]
    public async Task LatheEject_StowsSheetsIntoHeldBag()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid lathe = default;
        EntityUid steel = default;
        var uiOpened = false;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            lathe = SSpawnAtPosition("Autolathe", map.GridCoords);
            steel = SSpawnAtPosition("SheetSteel1", map.GridCoords);
            MakePowered(lathe);
            Server.PlayerMan.SetAttachedEntity(Pair.Player, user);

            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, bag);
            SEntMan.System<MaterialStorageSystem>().TryInsertMaterialEntity(user, steel, lathe);

            // Выдача материала теперь требует открытый интерфейс станка.
            uiOpened = SEntMan.System<SharedUserInterfaceSystem>().TryOpenUi(lathe, LatheUiKey.Key, user);

            var eject = new EjectMaterialMessage(SEntMan.GetNetEntity(lathe), "Steel", 1);
            var method = typeof(MaterialStorageSystem).GetMethod("OnEjectMessage", BindingFlags.NonPublic | BindingFlags.Instance);
            method!.Invoke(SEntMan.System<MaterialStorageSystem>(), [eject, new EntitySessionEventArgs(Pair.Player!)]);
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(uiOpened, Is.True);
            var sheets = SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities
                .Where(ent => SEntMan.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "SheetSteel1"
                              || SEntMan.HasComponent<StackComponent>(ent) && SEntMan.GetComponent<StackComponent>(ent).StackTypeId == "Steel")
                .ToList();
            Assert.That(sheets, Is.Not.Empty);
        });
    }

    /// <summary>
    /// Пустая рука достраивает каркас сталью из рюкзака.
    /// </summary>
    [Test]
    public async Task ConstructionHand_PullsSteelFromBackpack()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid girder = default;
        EntityUid steel = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            girder = SSpawnAtPosition("Girder", map.GridCoords);
            steel = SSpawnAtPosition("SheetSteel10", map.GridCoords);

            SEntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);
            SEntMan.System<SharedStorageSystem>().Insert(backpack, steel, out _, user: user);

            var interact = new InteractHandEvent(user, girder);
            SEntMan.EventBus.RaiseLocalEvent(girder, interact);
        });

        await RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(steel), Is.True);
            Assert.That(SEntMan.System<SharedStackSystem>().GetCount(steel), Is.EqualTo(8));
            Assert.That(SEntMan.Deleted(girder) || SEntMan.GetComponent<ConstructionComponent>(girder).Node == "wall", Is.True);
        });
    }

    /// <summary>
    /// Без галочки выгрузка сумки в процессор не загружает руду.
    /// </summary>
    [Test]
    public async Task OreBagDump_DoesNothingWhenExperimentalQolDisabled()
    {
        await OverrideCVar(Side.Client, FishCVars.ExperimentalQol, false);

        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid processor = default;
        EntityUid ore = default;
        var dumpHandled = false;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("OreBag", map.GridCoords);
            processor = SSpawnAtPosition("OreProcessor", map.GridCoords);
            ore = SSpawnAtPosition("SteelOre1", map.GridCoords);
            MakePowered(processor);

            SEntMan.System<SharedStorageSystem>().Insert(bag, ore, out _, user: user);

            var storage = SEntMan.GetComponent<StorageComponent>(bag);
            var queue = new Queue<EntityUid>(storage.Container.ContainedEntities.OrderBy(ent => SEntMan.GetNetEntity(ent)));
            var dump = new DumpEvent(queue, user, false, false);
            SEntMan.EventBus.RaiseLocalEvent(processor, ref dump);
            dumpHandled = dump.Handled;
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(dumpHandled, Is.False);
            Assert.That(SEntMan.EntityExists(ore), Is.True);
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Does.Contain(ore));
            Assert.That(SEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(processor, "RawIron"), Is.EqualTo(0));
        });
    }

    /// <summary>
    /// Запертое хранилище не отдаёт материал для шага строительства.
    /// </summary>
    [Test]
    public async Task ConstructionHand_IgnoresLockedStorage()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid lockbox = default;
        EntityUid girder = default;
        EntityUid steel = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            lockbox = SSpawnAtPosition("Lockbox", map.GridCoords);
            girder = SSpawnAtPosition("Girder", map.GridCoords);
            steel = SSpawnAtPosition("SheetSteel10", map.GridCoords);

            SEntMan.System<SharedStorageSystem>().Insert(lockbox, steel, out _, user: user);
            SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, lockbox);

            var interact = new InteractHandEvent(user, girder);
            SEntMan.EventBus.RaiseLocalEvent(girder, interact);
        });

        await RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedStackSystem>().GetCount(steel), Is.EqualTo(10));
            Assert.That(SEntMan.GetComponent<ConstructionComponent>(girder).Node, Is.Not.EqualTo("wall"));
        });
    }

    /// <summary>
    /// Стек, выброшенный во время шага строительства, больше не расходуется.
    /// </summary>
    [Test]
    public async Task ConstructionHand_DoesNotConsumeDroppedMaterial()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid backpack = default;
        EntityUid girder = default;
        EntityUid steel = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            girder = SSpawnAtPosition("Girder", map.GridCoords);
            steel = SSpawnAtPosition("SheetSteel10", map.GridCoords);

            SEntMan.System<InventorySystem>().TryEquip(user, backpack, "back", force: true);
            SEntMan.System<SharedStorageSystem>().Insert(backpack, steel, out _, user: user);

            var interact = new InteractHandEvent(user, girder);
            SEntMan.EventBus.RaiseLocalEvent(girder, interact);
        });

        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            containers.TryGetContainingContainer(steel, out var container);
            containers.Remove(steel, container!);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(steel, map.GridCoords);
        });

        await RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(steel), Is.True);
            Assert.That(SEntMan.System<SharedStackSystem>().GetCount(steel), Is.EqualTo(10));
            Assert.That(SEntMan.GetComponent<ConstructionComponent>(girder).Node, Is.Not.EqualTo("wall"));
        });
    }

    /// <summary>
    /// Предмет больше допустимого размера остаётся в сумке при выгрузке в открытый ящик.
    /// </summary>
    [Test]
    public async Task OpenCrateDump_LeavesOversizedItemInBag()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid crate = default;
        EntityUid oversized = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            crate = SSpawnAtPosition("CrateGenericSteel", map.GridCoords);
            oversized = SSpawnAtPosition("FishQolOversizedCrateItem", map.GridCoords);

            SEntMan.System<SharedStorageSystem>().Insert(bag, oversized, out _, user: user);
            SEntMan.System<SharedEntityStorageSystem>().TryOpenStorage(user, crate);
            Dump(bag, crate, user);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Does.Contain(oversized));
            Assert.That(SEntMan.System<SharedEntityStorageSystem>().IsOpen(crate), Is.True);
        });
    }

    /// <summary>
    /// Пока микроволновка готовит, сумка не добавляет в неё еду.
    /// </summary>
    [Test]
    public async Task MicrowaveDump_RefusesWhileCooking()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid microwave = default;
        EntityUid wheat = default;
        EntityUid extra = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            microwave = SSpawnAtPosition("KitchenMicrowave", map.GridCoords);
            wheat = SSpawnAtPosition("WheatBushel", map.GridCoords);
            extra = SSpawnAtPosition("WheatBushel", map.GridCoords);
            MakePowered(microwave);

            SEntMan.System<SharedStorageSystem>().Insert(bag, extra, out _, user: user);
            SEntMan.System<SharedContainerSystem>().Insert(wheat, SEntMan.GetComponent<MicrowaveComponent>(microwave).Storage);
            SEntMan.System<MicrowaveSystem>().Wzhzhzh(microwave, SEntMan.GetComponent<MicrowaveComponent>(microwave), user);
            Dump(bag, microwave, user);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ActiveMicrowaveComponent>(microwave), Is.True);
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Does.Contain(extra));
            Assert.That(SEntMan.GetComponent<MicrowaveComponent>(microwave).Storage.ContainedEntities, Does.Not.Contain(extra));
        });
    }

    /// <summary>
    /// Пока измельчитель работает, сумка не кладёт в камеру новые плоды.
    /// </summary>
    [Test]
    public async Task GrinderDump_RefusesWhileActive()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid bag = default;
        EntityUid grinder = default;
        EntityUid wheat = default;
        EntityUid chamberWheat = default;
        EntityUid beaker = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            AttachQolUser(user);
            bag = SSpawnAtPosition("PlantBag", map.GridCoords);
            grinder = SSpawnAtPosition("KitchenReagentGrinder", map.GridCoords);
            wheat = SSpawnAtPosition("WheatBushel", map.GridCoords);
            chamberWheat = SSpawnAtPosition("WheatBushel", map.GridCoords);
            beaker = SSpawnAtPosition("Beaker", map.GridCoords);
            MakePowered(grinder);

            SEntMan.System<ItemSlotsSystem>().TryInsert(grinder, ReagentGrinderComponent.BeakerSlotId, beaker, user);
            SEntMan.System<SharedContainerSystem>().Insert(chamberWheat, SEntMan.GetComponent<ReagentGrinderComponent>(grinder).InputContainer);
            SEntMan.System<SharedStorageSystem>().Insert(bag, wheat, out _, user: user);

            var start = typeof(SharedReagentGrinderSystem).GetMethod("StartGrinder", BindingFlags.NonPublic | BindingFlags.Instance);
            start!.Invoke(
                SEntMan.System<SharedReagentGrinderSystem>(),
                [new Entity<ReagentGrinderComponent>(grinder, SEntMan.GetComponent<ReagentGrinderComponent>(grinder)), GrinderProgram.Grind]);
            Dump(bag, grinder, user);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedReagentGrinderSystem>().IsActive(grinder), Is.True);
            Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Does.Contain(wheat));
            Assert.That(SEntMan.GetComponent<ReagentGrinderComponent>(grinder).InputContainer.ContainedEntities, Does.Not.Contain(wheat));
        });
    }

    /// <summary>
    /// Открытие настроек не роняет клиент на первой вкладке.
    /// </summary>
    [Test]
    public async Task OptionsMenu_OpensWithoutLayoutCrash()
    {
        OptionsMenu menu = default!;

        await Client.WaitPost(() =>
        {
            menu = Client.ResolveDependency<IUserInterfaceManager>().CreateWindow<OptionsMenu>();
            menu.OpenCentered();
        });

        await Pair.RunTicksSync(2);

        await Client.WaitAssertion(() =>
        {
            Assert.That(menu.IsOpen, Is.True);
        });

        await Client.WaitPost(() => menu.Close());
    }

    private bool Dump(EntityUid bag, EntityUid target, EntityUid user)
    {
        var storage = SEntMan.GetComponent<StorageComponent>(bag);
        var queue = new Queue<EntityUid>(storage.Container.ContainedEntities.OrderBy(ent => SEntMan.GetNetEntity(ent)));
        var dump = new DumpEvent(queue, user, false, false);
        SEntMan.EventBus.RaiseLocalEvent(target, ref dump);
        return dump.Handled;
    }

    private void MakePowered(EntityUid uid)
    {
        if (SEntMan.TryGetComponent<ApcPowerReceiverComponent>(uid, out var power))
        {
            power.NeedsPower = false;
            power.Powered = true;
        }
    }
}
