using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Armor;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests
{
    // Проверяет, что whitelist компонента AllowSuitStorage объединяются между родителями прототипов:
    // базовые ограничения одежды (только Item или только GasTank) сохраняются,
    // но при этом разрешаются предметы с тегом StringInstrument,
    // а обычная верхняя одежда разрешает только струнные инструменты.
    [TestFixture]
    public sealed class SuitStorageWhitelistTest : GameTest
    {
        [TestPrototypes]
        private const string Prototypes = @"
- type: entity
  name: HumanSuitStorageDummy
  id: HumanSuitStorageDummy
  components:
  - type: Inventory
  - type: ContainerContainer
  - type: Sprite
  - type: InventorySlots

- type: entity
  name: GuitarDummy
  id: GuitarDummy
  components:
  - type: Clothing
    slots: [suitStorage]
  - type: Item
    size: Tiny
  - type: Tag
    tags:
    - StringInstrument

- type: entity
  name: ArbitraryItemDummy
  id: ArbitraryItemDummy
  components:
  - type: Clothing
    slots: [suitStorage]
  - type: Item
    size: Tiny

- type: entity
  name: GasTankDummy
  id: GasTankDummy
  parent: GasTankBase
";

        [Test]
        public async Task Test()
        {
            var pair = Pair;
            var server = pair.Server;
            var testMap = await pair.CreateTestMap();
            var coordinates = testMap.GridCoords;

            InventorySystem invSystem = default!;
            var mapSystem = server.System<SharedMapSystem>();
            var entityMan = server.ResolveDependency<IEntityManager>();

            // Ожидаемый доступ к suit storage по архетипам одежды:
            // гитара (тег StringInstrument), произвольный Item, газовый баллон.
            // Ожидаемые компоненты whitelist (пустой список = ограничений по компонентам нет).
            var archetypes = new[]
            {
                ("ClothingOuterCoatBomber", true, false, false, Array.Empty<string>()),
                ("ClothingOuterArmorBasic", true, true, true, new[] { "Item" }),
                ("ClothingOuterSuitAtmosFire", true, true, true, new[] { "Item" }),
                ("ClothingOuterVestTank", true, false, true, new[] { "GasTank" }),
                ("ChangelingFleshClothingOuter", true, false, false, Array.Empty<string>()),
            };

            // Результаты изменяющих вызовов из WaitPost, проверяемые ниже в WaitAssertion.
            var nakedCanEquip = false;
            var nakedTryEquip = false;
            var results = new List<(string ClothingProto, EntityUid Clothing,
                bool ExpectGuitar, bool ExpectItem, bool ExpectTank, string[] ExpectComponents,
                bool OuterEquipped, bool CanGuitar, bool CanItem, bool CanTank,
                bool GuitarEquipped, bool GuitarInSlot, bool GuitarUnequipped)>();

            // Все изменения состояния (создание сущностей, экипировка) — только здесь;
            // проверки результатов вынесены в WaitAssertion ниже.
            await server.WaitPost(() =>
            {
                invSystem = entityMan.System<InventorySystem>();

                // Без надетой верхней одежды слот suit storage недоступен.
                var nakedHuman = entityMan.SpawnEntity("HumanSuitStorageDummy", coordinates);
                var loneGuitar = entityMan.SpawnEntity("GuitarDummy", coordinates);
                nakedCanEquip = invSystem.CanEquip(nakedHuman, loneGuitar, "suitstorage", out _);
                nakedTryEquip = invSystem.TryEquip(nakedHuman, loneGuitar, "suitstorage");

                foreach (var (clothingProto, expectGuitar, expectItem, expectTank, expectComponents) in archetypes)
                {
                    var human = entityMan.SpawnEntity("HumanSuitStorageDummy", coordinates);
                    var clothing = entityMan.SpawnEntity(clothingProto, coordinates);
                    var guitar = entityMan.SpawnEntity("GuitarDummy", coordinates);
                    var arbitraryItem = entityMan.SpawnEntity("ArbitraryItemDummy", coordinates);
                    var gasTank = entityMan.SpawnEntity("GasTankDummy", coordinates);

                    var outerEquipped = invSystem.TryEquip(human, clothing, "outerClothing");
                    // Проверки экипировки через реальную логику CanEquip.
                    var canGuitar = invSystem.CanEquip(human, guitar, "suitstorage", out _);
                    var canItem = invSystem.CanEquip(human, arbitraryItem, "suitstorage", out _);
                    var canTank = invSystem.CanEquip(human, gasTank, "suitstorage", out _);
                    // Реальный путь экипировки гитары через TryEquip.
                    var guitarEquipped = invSystem.TryEquip(human, guitar, "suitstorage");
                    var guitarInSlot = guitarEquipped
                        && invSystem.TryGetSlotEntity(human, "suitstorage", out var equipped)
                        && equipped == guitar;
                    var guitarUnequipped = !guitarEquipped || invSystem.TryUnequip(human, "suitstorage");

                    results.Add((clothingProto, clothing, expectGuitar, expectItem, expectTank, expectComponents,
                        outerEquipped, canGuitar, canItem, canTank, guitarEquipped, guitarInSlot, guitarUnequipped));
                }
            });

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(nakedCanEquip, Is.False,
                        "suitstorage must be unavailable without outer clothing");
                    Assert.That(nakedTryEquip, Is.False);
                });

                foreach (var result in results)
                {
                    var (clothingProto, clothing, expectGuitar, expectItem, expectTank, expectComponents,
                        outerEquipped, canGuitar, canItem, canTank, guitarEquipped, guitarInSlot, guitarUnequipped) = result;

                    Assert.Multiple(() =>
                    {
                        Assert.That(outerEquipped, Is.True,
                            $"{clothingProto} must equip to outerClothing");

                        // Итоговый объединённый whitelist заспавненной одежды.
                        Assert.That(entityMan.TryGetComponent<AllowSuitStorageComponent>(clothing, out var suitStorage), Is.True,
                            $"{clothingProto} must have AllowSuitStorageComponent");
                        if (suitStorage == null)
                            return;
                        Assert.That(suitStorage.Whitelist.RequireAll, Is.False,
                            $"{clothingProto} whitelist must not require all criteria");
                        Assert.That(suitStorage.Whitelist.RequireAllTags, Is.False,
                            $"{clothingProto} whitelist must not require all tags");
                        Assert.That(suitStorage.Whitelist.Tags != null
                            && suitStorage.Whitelist.Tags.Any(tag => tag.Id == "StringInstrument"), Is.True,
                            $"{clothingProto} whitelist must allow StringInstrument tag");
                        if (expectComponents.Length == 0)
                        {
                            Assert.That(suitStorage.Whitelist.Components, Is.Null.Or.Empty,
                                $"{clothingProto} whitelist must not allow any component");
                        }
                        else
                        {
                            Assert.That(suitStorage.Whitelist.Components, Does.Contain(expectComponents[0]),
                                $"{clothingProto} whitelist must allow {expectComponents[0]} component");
                        }

                        Assert.That(canGuitar, Is.EqualTo(expectGuitar),
                            $"{clothingProto}: guitar expected {expectGuitar}");
                        Assert.That(canItem, Is.EqualTo(expectItem),
                            $"{clothingProto}: arbitrary Item expected {expectItem}");
                        Assert.That(canTank, Is.EqualTo(expectTank),
                            $"{clothingProto}: gas tank expected {expectTank}");
                        Assert.That(guitarEquipped, Is.EqualTo(expectGuitar),
                            $"{clothingProto}: TryEquip guitar expected {expectGuitar}");
                        if (expectGuitar)
                        {
                            Assert.That(guitarInSlot, Is.True,
                                $"{clothingProto}: guitar must be in suitstorage after TryEquip");
                            Assert.That(guitarUnequipped, Is.True,
                                $"{clothingProto}: guitar must unequip from suitstorage");
                        }
                    });
                }
            });

            await server.WaitPost(() =>
            {
                mapSystem.DeleteMap(testMap.MapId);
            });
        }
    }
}
