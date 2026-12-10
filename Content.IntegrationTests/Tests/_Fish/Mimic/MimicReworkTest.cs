using Content.Server.NPC.HTN;
using Content.Shared._Fish.Mimic;
using Content.Shared.Actions.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Devour.Components;
using Content.Shared.Interaction;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.VoiceMask;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Mimic;

[TestFixture]
public sealed class MimicReworkTest
{
    [Test]
    public async Task TestMimicPrototypesAndAbilities()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            ProtoId<AntagPrototype> mimicAntagId = "Mimic";
            Assert.That(protoMan.TryIndex(mimicAntagId, out var antagProto), Is.True);
            Assert.That(antagProto!.Antagonist, Is.True);

            EntProtoId mimicRuleId = "MimicVendorRule";
            Assert.That(protoMan.HasIndex(mimicRuleId), Is.True);

            var mapData = entMan.System<Robust.Server.GameObjects.MapSystem>();
            mapData.CreateMap(out var mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            var prime = entMan.SpawnEntity("MobMimicPrime", coords);
            var lesser = entMan.SpawnEntity("MobMimic", coords);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.TryGetComponent<MimicComponent>(prime, out var primeComp), Is.True);
                Assert.That(primeComp!.IsPrime, Is.True);
                Assert.That(primeComp.IsDormant, Is.True);
                Assert.That(primeComp.JumpActionEntity, Is.Not.Null);
                Assert.That(primeComp.DisguiseActionEntity, Is.Not.Null);
                Assert.That(primeComp.ReproduceActionEntity, Is.Not.Null);

                Assert.That(entMan.TryGetComponent<MimicComponent>(lesser, out var lesserComp), Is.True);
                Assert.That(lesserComp!.IsPrime, Is.False);
                Assert.That(lesserComp.JumpActionEntity, Is.Not.Null);
                Assert.That(lesserComp.DisguiseActionEntity, Is.Null);
                Assert.That(lesserComp.ReproduceActionEntity, Is.Null);

                Assert.That(entMan.HasComponent<DevourerComponent>(prime), Is.True);
                Assert.That(entMan.HasComponent<StaminaDamageOnHitComponent>(prime), Is.True);
                Assert.That(entMan.TryGetComponent<VoiceMaskComponent>(prime, out var voiceMask), Is.True);
                Assert.That(voiceMask!.IsInnate, Is.True);
            });

            // Test dormant ambush wake-up on InteractHandEvent
            var human = entMan.SpawnEntity("MobHuman", new MapCoordinates(1, 0, mapId));
            var interactEv = new InteractHandEvent(human, lesser);
            entMan.EventBus.RaiseLocalEvent(lesser, interactEv);

            var wokenComp = entMan.GetComponent<MimicComponent>(lesser);
            Assert.That(wokenComp.IsDormant, Is.False);

            var htn = entMan.GetComponent<HTNComponent>(lesser);
            Assert.That(htn.RootTask.Task.Id, Is.EqualTo("SimpleHostileCompound"));

            var jumpAction = entMan.GetComponent<ActionComponent>(wokenComp.JumpActionEntity!.Value);
            Assert.That(jumpAction.Cooldown, Is.Not.Null);

            // Test Prime disguise & reproduce on a nearby crate
            var crate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(1, 1, mapId));
            var disguiseEv = new MimicDisguiseActionEvent { Performer = prime, Target = crate };
            entMan.EventBus.RaiseLocalEvent(prime, disguiseEv);

            var primeMimic = entMan.GetComponent<MimicComponent>(prime);
            Assert.That(primeMimic.DisguiseProto?.Id, Is.EqualTo("CrateGenericSteel"));

            var reproduceEv = new MimicReproduceActionEvent { Performer = prime };
            entMan.EventBus.RaiseLocalEvent(prime, reproduceEv);

            Assert.That(primeMimic.ReproduceSpawnedCount, Is.EqualTo(1));
            Assert.That(entMan.Deleted(crate), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
