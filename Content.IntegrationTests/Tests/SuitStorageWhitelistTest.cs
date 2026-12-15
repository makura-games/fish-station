using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Armor;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests
{
    // Tests that AllowSuitStorage whitelists merge across prototype parents:
    // clothing bases restricting suit storage to Item or GasTank keep those
    // restrictions while also allowing StringInstrument-tagged items,
    // and plain outer clothing allows only string instruments.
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

            // Expected suit storage access per clothing archetype:
            // guitar (StringInstrument tag), arbitrary Item, gas tank.
            // Expected whitelist components (null = no component restriction).
            var archetypes = new[]
            {
                ("ClothingOuterCoatBomber", true, false, false, (string[]?) null),
                ("ClothingOuterArmorBasic", true, true, true, new[] { "Item" }),
                ("ClothingOuterSuitAtmosFire", true, true, true, new[] { "Item" }),
                ("ClothingOuterVestTank", true, false, true, new[] { "GasTank" }),
                ("ChangelingFleshClothingOuter", true, false, false, (string[]?) null),
            };

            await server.WaitAssertion(() =>
            {
                invSystem = entityMan.System<InventorySystem>();

                // No outer clothing equipped: suit storage slot is unavailable.
                var nakedHuman = entityMan.SpawnEntity("HumanSuitStorageDummy", coordinates);
                var loneGuitar = entityMan.SpawnEntity("GuitarDummy", coordinates);
                Assert.Multiple(() =>
                {
                    Assert.That(invSystem.CanEquip(nakedHuman, loneGuitar, "suitstorage", out _), Is.False,
                        "suitstorage must be unavailable without outer clothing");
                    Assert.That(invSystem.TryEquip(nakedHuman, loneGuitar, "suitstorage"), Is.False);
                });

                foreach (var (clothingProto, expectGuitar, expectItem, expectTank, expectComponents) in archetypes)
                {
                    var human = entityMan.SpawnEntity("HumanSuitStorageDummy", coordinates);
                    var clothing = entityMan.SpawnEntity(clothingProto, coordinates);
                    var guitar = entityMan.SpawnEntity("GuitarDummy", coordinates);
                    var arbitraryItem = entityMan.SpawnEntity("ArbitraryItemDummy", coordinates);
                    var gasTank = entityMan.SpawnEntity("GasTankDummy", coordinates);

                    Assert.Multiple(() =>
                    {
                        Assert.That(invSystem.TryEquip(human, clothing, "outerClothing"), Is.True,
                            $"{clothingProto} must equip to outerClothing");

                        // Effective merged whitelist of the spawned clothing prototype.
                        Assert.That(entityMan.TryGetComponent(clothing, out AllowSuitStorageComponent? suitStorage), Is.True,
                            $"{clothingProto} must have AllowSuitStorageComponent");
                        Assert.That(suitStorage.Whitelist.RequireAll, Is.False,
                            $"{clothingProto} whitelist must not require all criteria");
                        Assert.That(suitStorage.Whitelist.RequireAllTags, Is.False,
                            $"{clothingProto} whitelist must not require all tags");
                        Assert.That(suitStorage.Whitelist.Tags != null
                            && suitStorage.Whitelist.Tags.Any(tag => tag.Id == "StringInstrument"), Is.True,
                            $"{clothingProto} whitelist must allow StringInstrument tag");
                        if (expectComponents == null)
                        {
                            Assert.That(suitStorage.Whitelist.Components, Is.Null.Or.Empty,
                                $"{clothingProto} whitelist must not allow any component");
                        }
                        else
                        {
                            Assert.That(suitStorage.Whitelist.Components, Does.Contain(expectComponents[0]),
                                $"{clothingProto} whitelist must allow {expectComponents[0]} component");
                        }

                        // Equip checks against the real CanEquip logic.
                        Assert.That(invSystem.CanEquip(human, guitar, "suitstorage", out _), Is.EqualTo(expectGuitar),
                            $"{clothingProto}: guitar expected {expectGuitar}");
                        Assert.That(invSystem.CanEquip(human, arbitraryItem, "suitstorage", out _), Is.EqualTo(expectItem),
                            $"{clothingProto}: arbitrary Item expected {expectItem}");
                        Assert.That(invSystem.CanEquip(human, gasTank, "suitstorage", out _), Is.EqualTo(expectTank),
                            $"{clothingProto}: gas tank expected {expectTank}");

                        // Real equip path for the guitar.
                        Assert.That(invSystem.TryEquip(human, guitar, "suitstorage"), Is.EqualTo(expectGuitar),
                            $"{clothingProto}: TryEquip guitar expected {expectGuitar}");
                        if (expectGuitar)
                        {
                            Assert.That(invSystem.TryGetSlotEntity(human, "suitstorage", out var equipped)
                                && equipped == guitar, Is.True,
                                $"{clothingProto}: guitar must be in suitstorage after TryEquip");
                            Assert.That(invSystem.TryUnequip(human, "suitstorage"), Is.True);
                        }
                    });
                }
            });

            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                mapSystem.DeleteMap(testMap.MapId);
            });
        }
    }
}
