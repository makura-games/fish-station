using Content.Server._Fish.Mimic;
using Content.Server.NPC.HTN;
using Content.Shared._Fish.Mimic;
using Content.Shared.NPC;
using Content.Shared.Actions.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Devour.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Roles;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.VoiceMask;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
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

            var prime = entMan.SpawnEntity("FishMobMimicPrimeFish", coords);
            var lesser = entMan.SpawnEntity("FishMobMimicFish", coords);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.TryGetComponent<MimicComponent>(prime, out var primeComp), Is.True);
                Assert.That(primeComp!.IsPrime, Is.True);
                Assert.That(primeComp.IsDormant, Is.True);
                Assert.That(entMan.HasComponent<ActiveNPCComponent>(prime), Is.False);
                Assert.That(primeComp.JumpActionEntity, Is.Not.Null);
                Assert.That(primeComp.DisguiseActionEntity, Is.Not.Null);
                Assert.That(primeComp.ReproduceActionEntity, Is.Not.Null);

                Assert.That(entMan.TryGetComponent<MimicComponent>(lesser, out var lesserComp), Is.True);
                Assert.That(lesserComp!.IsPrime, Is.False);
                Assert.That(entMan.HasComponent<ActiveNPCComponent>(lesser), Is.False);
                Assert.That(lesserComp.JumpActionEntity, Is.Not.Null);
                Assert.That(lesserComp.DisguiseActionEntity, Is.Null);
                Assert.That(lesserComp.ReproduceActionEntity, Is.Null);

                Assert.That(entMan.HasComponent<DevourerComponent>(prime), Is.True);
                Assert.That(entMan.HasComponent<StaminaDamageOnHitComponent>(prime), Is.True);
                Assert.That(entMan.TryGetComponent<VoiceMaskComponent>(prime, out var voiceMask), Is.True);
                Assert.That(voiceMask!.IsInnate, Is.True);
                Assert.That(entMan.TryGetComponent<MeleeWeaponComponent>(lesser, out var lesserMelee), Is.True);
                Assert.That(lesserMelee!.Animation.Id, Is.EqualTo("WeaponArcBite"));
            });

            var mimicSys = entMan.System<MimicSystem>();
            var xformSys = entMan.System<SharedTransformSystem>();

            // Zero-direction jump should fail without waking or starting cooldown
            var jumpOnSelfEv = new MimicJumpActionEvent
            {
                Performer = prime,
                Target = xformSys.GetMoverCoordinates(prime),
            };
            entMan.EventBus.RaiseLocalEvent(prime, jumpOnSelfEv);
            Assert.That(jumpOnSelfEv.Handled, Is.False);
            Assert.That(entMan.GetComponent<MimicComponent>(prime).IsDormant, Is.True);
            Assert.That(entMan.GetComponent<ActionComponent>(entMan.GetComponent<MimicComponent>(prime).JumpActionEntity!.Value).Cooldown, Is.Null);

            // Test dormant ambush wake-up on InteractHandEvent
            var human = entMan.SpawnEntity("MobHuman", new MapCoordinates(1, 0, mapId));
            var interactEv = new InteractHandEvent(human, lesser);
            entMan.EventBus.RaiseLocalEvent(lesser, interactEv);

            var wokenComp = entMan.GetComponent<MimicComponent>(lesser);
            Assert.That(wokenComp.IsDormant, Is.False);
            Assert.That(entMan.HasComponent<ActiveNPCComponent>(lesser), Is.True);

            var htn = entMan.GetComponent<HTNComponent>(lesser);
            Assert.That(htn.RootTask.Task.Id, Is.EqualTo("SimpleHostileCompound"));

            var jumpAction = entMan.GetComponent<ActionComponent>(wokenComp.JumpActionEntity!.Value);
            Assert.That(jumpAction.Cooldown, Is.Not.Null);

            // Test Prime disguise & reproduce on a nearby crate with an item inside
            var crate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(1, 1, mapId));
            var itemInside = entMan.SpawnEntity("Crowbar", new MapCoordinates(1, 1, mapId));
            var entityStorage = entMan.System<SharedEntityStorageSystem>();
            entityStorage.Insert(itemInside, crate);

            mimicSys.WakeUp((prime, entMan.GetComponent<MimicComponent>(prime)));
            Assert.That(entMan.HasComponent<ActiveNPCComponent>(prime), Is.True);

            var disguiseEv = new MimicDisguiseActionEvent { Performer = prime, Target = crate };
            entMan.EventBus.RaiseLocalEvent(prime, disguiseEv);
            Assert.That(disguiseEv.Handled, Is.True);

            var primeMimic = entMan.GetComponent<MimicComponent>(prime);
            Assert.That(primeMimic.DisguiseProto?.Id, Is.EqualTo("CrateGenericSteel"));
            Assert.That(primeMimic.IsDormant, Is.True);
            Assert.That(entMan.HasComponent<ActiveNPCComponent>(prime), Is.False);

            var reproduceEv = new MimicReproduceActionEvent { Performer = prime };
            entMan.EventBus.RaiseLocalEvent(prime, reproduceEv);
            Assert.That(reproduceEv.Handled, Is.True);

            Assert.That(primeMimic.ReproduceSpawnedCount, Is.EqualTo(1));
            Assert.That(entMan.Deleted(crate), Is.True);
            Assert.That(entMan.Deleted(itemInside), Is.False);

            // Reproduce should abort without deleting storage or incrementing count if an unremoveable item remains inside
            var lockedCrate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(1, 2, mapId));
            var unremoveableItem = entMan.SpawnEntity("Crowbar", new MapCoordinates(1, 2, mapId));
            entMan.AddComponent<UnremoveableComponent>(unremoveableItem);
            entityStorage.Insert(unremoveableItem, lockedCrate);

            Assert.That(mimicSys.DoReproduce((prime, primeMimic), lockedCrate), Is.False);
            Assert.That(entMan.Deleted(lockedCrate), Is.False);
            Assert.That(entMan.Deleted(unremoveableItem), Is.False);
            Assert.That(primeMimic.ReproduceSpawnedCount, Is.EqualTo(1));

            // PlayerDetachedEvent should keep dormant mimic asleep and restore hostile AI on awake mimic
            var dormantMimic = entMan.SpawnEntity("FishMobMimicFish", new MapCoordinates(2, 0, mapId));
            entMan.EventBus.RaiseLocalEvent(dormantMimic, new PlayerDetachedEvent(dormantMimic, null!));
            Assert.That(entMan.HasComponent<ActiveNPCComponent>(dormantMimic), Is.False);
            Assert.That(entMan.GetComponent<HTNComponent>(dormantMimic).Enabled, Is.False);

            var awakeMimic = entMan.SpawnEntity("FishMobMimicFish", new MapCoordinates(2, 1, mapId));
            var awakeComp = entMan.GetComponent<MimicComponent>(awakeMimic);
            awakeComp.IsDormant = false;
            entMan.EventBus.RaiseLocalEvent(awakeMimic, new PlayerDetachedEvent(awakeMimic, null!));
            Assert.That(entMan.HasComponent<ActiveNPCComponent>(awakeMimic), Is.True);
            var awakeHtn = entMan.GetComponent<HTNComponent>(awakeMimic);
            Assert.That(awakeHtn.Enabled, Is.True);
            Assert.That(awakeHtn.RootTask.Task.Id, Is.EqualTo("SimpleHostileCompound"));
        });

        await pair.CleanReturnAsync();
    }
}
