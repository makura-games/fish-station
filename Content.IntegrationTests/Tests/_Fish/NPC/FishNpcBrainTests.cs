using Content.IntegrationTests.Fixtures;
using Content.Server._Fish.NPC;
using Content.Server.NPC.HTN;
using Content.Shared._Fish.NPC;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.NPC;

[TestFixture]
public sealed class FishNpcBrainTests : GameTest
{
    private static readonly ProtoId<NpcFactionPrototype> NanotrasenFaction = "NanoTrasen";

    [Test]
    public async Task ExpeditionPirateKeepsHtnAndGetsSquadBrain()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Knife", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<HTNComponent>(pirate), Is.True, "Старый HTN должен остаться на сущности");
            Assert.That(entMan.TryGetComponent<FishNpcBrainComponent>(pirate, out var brain), Is.True);
            Assert.That(brain!.DisableHtn, Is.True);
            Assert.That(entMan.GetComponent<HTNComponent>(pirate).Enabled, Is.False, "Планировщик HTN выключается, пока работает мозг");
        });
    }

    [Test]
    public async Task BaseMechHasNanotrasenFaction()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid mech = default;

        await server.WaitPost(() =>
        {
            mech = entMan.SpawnEntity("MechRipley", testMap.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            var faction = server.System<NpcFactionSystem>();
            Assert.That(entMan.HasComponent<NpcFactionMemberComponent>(mech), Is.True);
            Assert.That(faction.IsMember(mech, NanotrasenFaction), Is.True);
        });
    }

    [Test]
    public async Task ComplexHostileAiCanClimbHolobarriers()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Pistol", testMap.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            var blackboard = entMan.GetComponent<HTNComponent>(pirate).Blackboard;
            Assert.That(blackboard.GetValueOrDefault<bool>("NavClimb", entMan), Is.True);
        });
    }

    [Test]
    public void SquadSizeRangeGrowsWithFactionCount()
    {
        FishNpcBrainSystem.GetSquadSizeRange(1, 0, out var minOne, out var maxOne);
        Assert.That(minOne, Is.EqualTo(1));
        Assert.That(maxOne, Is.EqualTo(1));

        FishNpcBrainSystem.GetSquadSizeRange(4, 0, out var minFour, out var maxFour);
        Assert.That(minFour, Is.EqualTo(2));
        Assert.That(maxFour, Is.GreaterThanOrEqualTo(minFour));
        Assert.That(maxFour, Is.LessThanOrEqualTo(4));

        FishNpcBrainSystem.GetSquadSizeRange(18, 0, out var minMany, out var maxMany);
        Assert.That(minMany, Is.EqualTo(3));
        Assert.That(maxMany, Is.EqualTo(8));
        Assert.That(maxMany, Is.GreaterThan(4), "При большой численности отряд может быть больше прежних четырёх");
    }

    [Test]
    public void FactionStylesMatchExpeditionFactions()
    {
        Assert.That(FishNpcBrainSystem.ClassifyFaction("Pirate"), Is.EqualTo(FishNpcFactionStyle.Pirate));
        Assert.That(FishNpcBrainSystem.ClassifyFaction("Soviet"), Is.EqualTo(FishNpcFactionStyle.Soviet));
        Assert.That(FishNpcBrainSystem.ClassifyFaction("SiliconsExpedition"), Is.EqualTo(FishNpcFactionStyle.Silicon));
    }

    [Test]
    public async Task ExpeditionNpcGetsVirtualStorageWithoutExtraLoot()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;
        EntityUid player = default;
        var inventoryBefore = 0;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Pistol", testMap.GridCoords);
            player = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<FishNpcVirtualStorageComponent>(pirate, out var storage), Is.True);
            Assert.That(storage!.Slots, Has.Count.EqualTo(7));
            foreach (var slot in storage.Slots)
                Assert.That(slot.Charges, Is.EqualTo(slot.MaxCharges));

            var inventory = server.System<InventorySystem>();
            inventoryBefore = CountGear(inventory, pirate);

            var virtualStorage = server.System<FishNpcVirtualStorageSystem>();
            Assert.That(virtualStorage.TryReadyItem(pirate, FishNpcVirtualItemKind.Medical, out var gauze), Is.True);
            Assert.That(entMan.HasComponent<FishNpcVirtualItemComponent>(gauze), Is.True);
            Assert.That(CountGear(inventory, pirate), Is.EqualTo(inventoryBefore),
                "Виртуальный предмет не должен попадать в инвентарь, который лутают игроки");

            var containers = server.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(gauze, out var container), Is.True);
            Assert.That(container!.ID, Is.EqualTo(FishNpcVirtualStorageComponent.ContainerId));

            var hands = server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(player, gauze), Is.False,
                "Игрок не должен подобрать виртуальный предмет NPC");
        });
    }

    [Test]
    public async Task VirtualStorageChargeRestoresGradually()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Knife", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        await server.WaitPost(() =>
        {
            var storage = entMan.GetComponent<FishNpcVirtualStorageComponent>(pirate);
            var medical = storage.Slots.Find(slot => slot.Kind == FishNpcVirtualItemKind.Medical);
            Assert.That(medical, Is.Not.Null);
            medical!.Charges = 0;
            medical.RechargeSeconds = 0.2f;
            medical.NextRecharge = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
        });

        await server.WaitRunTicks(20);

        await server.WaitAssertion(() =>
        {
            var storage = entMan.GetComponent<FishNpcVirtualStorageComponent>(pirate);
            var medical = storage.Slots.Find(slot => slot.Kind == FishNpcVirtualItemKind.Medical);
            Assert.That(medical!.Charges, Is.GreaterThan(0), "Виртуальный запас должен постепенно восстанавливаться");
        });
    }

    private static int CountGear(InventorySystem inventory, EntityUid uid)
    {
        var count = 0;
        foreach (var _ in inventory.GetHandOrInventoryEntities(uid))
            count++;
        return count;
    }
}
