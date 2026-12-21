using Content.IntegrationTests.Fixtures;
using Content.Server.NPC.HTN;
using Content.Shared._Fish.NPC;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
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
}
