using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Lock.Visualizers;
using Content.Client.Storage.Visualizers;
using Content.Client.VendingMachines;
using Content.Client.Wires.Visualizers;
using Content.Server._Fish.Mimic;
using Content.Server._Sunrise.TTS;
using Content.Server.GameTicking;
using Content.Server.NPC.HTN;
using Content.Server.Station.Systems;
using Content.Server.VoiceMask;
using Content.Shared._Fish.Mimic;
using Content.Shared._Sunrise.TTS;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Devour;
using Content.Shared.Devour.Components;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Gibbing;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Labels;
using Content.Shared.Lock;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NameIdentifier;
using Content.Shared.NPC;
using Content.Shared.Roles;
using Content.Shared.Speech;
using Content.Shared.Station;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.VoiceMask;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Mimic;

[TestFixture]
public sealed class MimicReworkTest
{
    private static readonly EntProtoId MimicVendorRuleId = "MimicVendorRule";
    private static readonly ProtoId<AntagPrototype> MimicAntagId = "FishMimic";
    private static readonly ProtoId<TagPrototype> DoorBumpOpenerTag = "DoorBumpOpener";
    private static readonly ProtoId<TagPrototype> FootstepSoundTag = "FootstepSound";

    [Test]
    public async Task Mimic_PrototypesAbilitiesTagsAndVoice_MatchSpecification()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();

        MapId mapId = default;
        MapId otherMapId = default;
        EntityUid prime = default;
        EntityUid lesser = default;
        EntityUid crate = default;
        EntityUid itemInside = default;
        EntityUid farCrate = default;
        EntityUid capCrate = default;
        EntityUid dormantMimic = default;
        EntityUid awakeMimic = default;
        EntityUid validNearbyCrate = default;
        string crateName = string.Empty;

        ProtoId<TTSVoicePrototype> initialVoice = default;
        TransformSpeakerVoiceEvent voiceInactiveEv = default!;
        TransformSpeakerVoiceEvent voiceActiveEv = default!;
        SeeIdentityAttemptEvent seeIdentityEv = default!;
        MimicJumpActionEvent jumpOnSelfEv = default!;
        bool jumpOtherMapResult = true;
        bool primeDormantAfterFailedJumps = false;
        ActionCooldown? primeJumpCooldownAfterFailedJumps = null;
        bool primeActiveAfterWake = false;
        MimicDisguiseActionEvent disguiseEv = default!;
        bool disguiseFarResult = true;
        MimicReproduceActionEvent reproduceEv = default!;
        bool canReproduceAtCap = true;
        bool doReproduceAtCap = true;
        bool awakeActiveAfterDetach = false;
        bool awakeHtnEnabledAfterDetach = false;
        string awakeHtnTaskAfterDetach = string.Empty;
        bool awakeActiveAfterCritDetach = true;
        bool awakeHtnEnabledAfterCritDetach = true;

        await server.WaitPost(() =>
        {
            var mapData = entMan.System<Robust.Server.GameObjects.MapSystem>();
            mapData.CreateMap(out mapId);
            mapData.CreateMap(out otherMapId);
            var coords = new MapCoordinates(0, 0, mapId);

            prime = entMan.SpawnEntity("FishMobMimicPrime", coords);
            lesser = entMan.SpawnEntity("FishMobMimic", coords);

            initialVoice = entMan.GetComponent<TTSComponent>(prime).VoicePrototypeId!.Value;
            entMan.EventBus.RaiseLocalEvent(prime, new VoiceMaskChangeVoiceMessage("Charlotte") { Actor = prime });
            voiceInactiveEv = new TransformSpeakerVoiceEvent(prime, initialVoice);
            entMan.EventBus.RaiseLocalEvent(prime, voiceInactiveEv);

            entMan.EventBus.RaiseLocalEvent(prime, new VoiceMaskToggleMessage { Actor = prime });
            voiceActiveEv = new TransformSpeakerVoiceEvent(prime, initialVoice);
            entMan.EventBus.RaiseLocalEvent(prime, voiceActiveEv);

            seeIdentityEv = new SeeIdentityAttemptEvent();
            entMan.EventBus.RaiseLocalEvent(prime, seeIdentityEv);

            var mimicSys = entMan.System<MimicSystem>();
            var xformSys = entMan.System<SharedTransformSystem>();
            var mobStateSys = entMan.System<MobStateSystem>();

            // Прыжок с нулевым вектором или на другую карту должен отклоняться без пробуждения и без запуска кулдауна.
            jumpOnSelfEv = new MimicJumpActionEvent
            {
                Performer = prime,
                Target = xformSys.GetMoverCoordinates(prime),
            };
            entMan.EventBus.RaiseLocalEvent(prime, jumpOnSelfEv);
            jumpOtherMapResult = mimicSys.TryJump(prime, new MapCoordinates(5, 5, otherMapId));
            primeDormantAfterFailedJumps = entMan.GetComponent<MimicComponent>(prime).IsDormant;
            primeJumpCooldownAfterFailedJumps = entMan.GetComponent<ActionComponent>(
                entMan.GetComponent<MimicComponent>(prime).JumpActionEntity!.Value).Cooldown;

            // Проверяем пробуждение засады при взаимодействии рукой.
            var human = entMan.SpawnEntity("MobHuman", new MapCoordinates(1, 0, mapId));
            var interactEv = new InteractHandEvent(human, lesser);
            entMan.EventBus.RaiseLocalEvent(lesser, interactEv);

            // Проверяем маскировку и размножение Прайм-мимика на ближайшем ящике с предметом внутри.
            crate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(1, 1, mapId));
            crateName = entMan.GetComponent<MetaDataComponent>(crate).EntityName;
            itemInside = entMan.SpawnEntity("Crowbar", new MapCoordinates(1, 1, mapId));
            var entityStorage = entMan.System<SharedEntityStorageSystem>();
            entityStorage.Insert(itemInside, crate);

            mimicSys.WakeUp((prime, entMan.GetComponent<MimicComponent>(prime)));
            primeActiveAfterWake = entMan.HasComponent<ActiveNPCComponent>(prime);

            disguiseEv = new MimicDisguiseActionEvent { Performer = prime, Target = crate };
            entMan.EventBus.RaiseLocalEvent(prime, disguiseEv);

            // Маскировка под слишком далёкий объект должна отклоняться даже при прямом вызове API.
            farCrate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(10, 10, mapId));
            disguiseFarResult = mimicSys.TryDisguise(prime, farCrate);

            reproduceEv = new MimicReproduceActionEvent { Performer = prime };
            entMan.EventBus.RaiseLocalEvent(prime, reproduceEv);

            // После достижения MaxReproduceCount размножение должно отклоняться без удаления ящика.
            capCrate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(1, 2, mapId));
            var primeMimic = entMan.GetComponent<MimicComponent>(prime);
            var savedCount = primeMimic.ReproduceSpawnedCount;
            primeMimic.ReproduceSpawnedCount = primeMimic.MaxReproduceCount;
            canReproduceAtCap = mimicSys.CanReproduce((prime, primeMimic), out _, quiet: true);
            doReproduceAtCap = mimicSys.DoReproduce((prime, primeMimic), capCrate);
            primeMimic.ReproduceSpawnedCount = savedCount;

            // При отсоединении игрока спящий мимик остаётся неактивным, а бодрствующий живой мимик включает враждебный ИИ.
            dormantMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(2, 0, mapId));
            entMan.EventBus.RaiseLocalEvent(dormantMimic, new PlayerDetachedEvent(dormantMimic, null!));

            awakeMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(2, 1, mapId));
            var awakeComp = entMan.GetComponent<MimicComponent>(awakeMimic);
            awakeComp.IsDormant = false;
            entMan.EventBus.RaiseLocalEvent(awakeMimic, new PlayerDetachedEvent(awakeMimic, null!));
            awakeActiveAfterDetach = entMan.HasComponent<ActiveNPCComponent>(awakeMimic);
            var awakeHtn = entMan.GetComponent<HTNComponent>(awakeMimic);
            awakeHtnEnabledAfterDetach = awakeHtn.Enabled;
            awakeHtnTaskAfterDetach = awakeHtn.RootTask.Task.Id;

            // Мимик в критическом состоянии (Critical) не должен будить ИИ и использовать способности.
            mobStateSys.ChangeMobState(awakeMimic, MobState.Critical);
            entMan.EventBus.RaiseLocalEvent(awakeMimic, new PlayerDetachedEvent(awakeMimic, null!));
            awakeActiveAfterCritDetach = entMan.HasComponent<ActiveNPCComponent>(awakeMimic);
            awakeHtnEnabledAfterCritDetach = entMan.GetComponent<HTNComponent>(awakeMimic).Enabled;

            validNearbyCrate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(1, 0, mapId));
            mobStateSys.ChangeMobState(prime, MobState.Critical);
        });

        await server.WaitAssertion(() =>
        {
            var actionBlocker = entMan.System<ActionBlockerSystem>();
            var mimicSys = entMan.System<MimicSystem>();
            var tagSys = entMan.System<TagSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(protoMan.TryIndex(MimicAntagId, out var antagProto), Is.True);
                Assert.That(antagProto!.Antagonist, Is.True);
                Assert.That(antagProto.PlayTimeTracker, Is.EqualTo("FishAntagMimic"));

                Assert.That(protoMan.HasIndex(MimicVendorRuleId), Is.True);

                Assert.That(tagSys.HasTag(prime, DoorBumpOpenerTag), Is.True);
                Assert.That(tagSys.HasTag(prime, FootstepSoundTag), Is.True);
                Assert.That(tagSys.HasTag(lesser, DoorBumpOpenerTag), Is.True);
                Assert.That(tagSys.HasTag(lesser, FootstepSoundTag), Is.True);

                Assert.That(entMan.TryGetComponent<MimicComponent>(prime, out var primeComp), Is.True);
                Assert.That(primeComp!.IsPrime, Is.True);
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
                Assert.That(voiceMask.OverrideIdentity, Is.False);
                Assert.That(entMan.TryGetComponent<SpeechComponent>(prime, out var primeSpeech), Is.True);
                Assert.That(primeSpeech!.Enabled, Is.True);
                Assert.That(entMan.TryGetComponent<SpeechComponent>(lesser, out var lesserSpeech), Is.True);
                Assert.That(lesserSpeech!.Enabled, Is.True);
                Assert.That(entMan.TryGetComponent<TTSComponent>(prime, out var primeTts), Is.True);
                Assert.That(primeTts!.VoicePrototypeId, Is.Not.Null);
                Assert.That(entMan.TryGetComponent<MeleeWeaponComponent>(lesser, out var lesserMelee), Is.True);
                Assert.That(lesserMelee!.Animation.Id, Is.EqualTo("WeaponArcBite"));

                Assert.That(actionBlocker.CanSpeak(lesser), Is.True);
                Assert.That(voiceInactiveEv.VoiceId, Is.EqualTo(initialVoice));
                Assert.That(voiceActiveEv.VoiceId.Id, Is.EqualTo("Charlotte"));
                Assert.That(seeIdentityEv.NameOverride, Is.Null);

                Assert.That(jumpOnSelfEv.Handled, Is.False);
                Assert.That(jumpOtherMapResult, Is.False);
                Assert.That(primeDormantAfterFailedJumps, Is.True);
                Assert.That(primeJumpCooldownAfterFailedJumps, Is.Null);

                Assert.That(lesserComp.IsDormant, Is.False);
                Assert.That(entMan.HasComponent<ActiveNPCComponent>(lesser), Is.True);
                Assert.That(entMan.GetComponent<HTNComponent>(lesser).RootTask.Task.Id, Is.EqualTo("SimpleHostileCompound"));
                Assert.That(entMan.GetComponent<ActionComponent>(lesserComp.JumpActionEntity!.Value).Cooldown, Is.Not.Null);

                Assert.That(primeActiveAfterWake, Is.True);
                Assert.That(disguiseEv.Handled, Is.True);
                Assert.That(primeComp.DisguiseProto?.Id, Is.EqualTo("CrateGenericSteel"));
                Assert.That(primeComp.IsDormant, Is.True);
                Assert.That(entMan.HasComponent<ActiveNPCComponent>(prime), Is.False);
                Assert.That(entMan.HasComponent<NameIdentifierComponent>(prime), Is.False);
                Assert.That(entMan.GetComponent<MetaDataComponent>(prime).EntityName, Is.EqualTo(crateName));
                Assert.That(disguiseFarResult, Is.False);

                Assert.That(reproduceEv.Handled, Is.True);
                Assert.That(primeComp.ReproduceSpawnedCount, Is.EqualTo(1));
                Assert.That(entMan.Deleted(crate), Is.True);
                Assert.That(entMan.Deleted(itemInside), Is.False);

                Assert.That(canReproduceAtCap, Is.False);
                Assert.That(doReproduceAtCap, Is.False);
                Assert.That(entMan.Deleted(capCrate), Is.False);

                Assert.That(entMan.HasComponent<ActiveNPCComponent>(dormantMimic), Is.False);
                Assert.That(entMan.GetComponent<HTNComponent>(dormantMimic).Enabled, Is.False);
                Assert.That(awakeActiveAfterDetach, Is.True);
                Assert.That(awakeHtnEnabledAfterDetach, Is.True);
                Assert.That(awakeHtnTaskAfterDetach, Is.EqualTo("SimpleHostileCompound"));
                Assert.That(awakeActiveAfterCritDetach, Is.False);
                Assert.That(awakeHtnEnabledAfterCritDetach, Is.False);

                Assert.That(mimicSys.CanJump(prime, new MapCoordinates(1, 0, mapId), out _), Is.False);
                Assert.That(mimicSys.CanDisguise(prime, validNearbyCrate), Is.False);
                Assert.That(mimicSys.CanReproduce(prime, out _), Is.False);
            });
        });

        await server.WaitPost(() =>
        {
            var mapData = entMan.System<Robust.Server.GameObjects.MapSystem>();
            mapData.DeleteMap(mapId);
            mapData.DeleteMap(otherMapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Mimic_TargetRestrictionsObstructionAndRule_FilterProperly()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
        });
        var server = pair.Server;

        var entMan = server.ResolveDependency<IEntityManager>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        EntityUid prime = default;
        EntityUid lockedLocker = default;
        EntityUid grille = default;
        EntityUid window = default;
        EntityUid smes = default;
        EntityUid comms = default;
        EntityUid analyzer = default;
        EntityUid morgue = default;
        EntityUid wallCloset = default;
        EntityUid artifactContainer = default;
        EntityUid woodenGrave = default;
        EntityUid stoneGrave = default;
        EntityUid openCrate = default;
        EntityUid stealthBox = default;
        EntityUid cursedCloset = default;
        EntityUid occupiedCrate = default;
        EntityUid unremoveableCrate = default;
        EntityUid normalItemInUnremoveableCrate = default;
        EntityUid unremoveableItem = default;
        EntityUid vending = default;
        EntityUid crateBehindWall = default;

        bool lockedReproduceResult = true;
        bool unremoveableReproduceResult = true;
        bool normalItemStillInsideUnremoveableCrate = false;
        bool crateValidBeforeRule = false;
        bool vendingValidBeforeRule = false;
        bool canDisguiseBehindWall = true;
        bool canReproduceBehindWall = true;
        List<EntityUid> candidatesBehindWall = new();
        bool doReproduceBehindWall = true;
        int mimicsBeforeRule = 0;
        bool ruleStarted = false;
        int spawnedPrimeCount = 0;
        int spawnedLesserCount = 0;
        int spawnedDisguisedCount = 0;

        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<Robust.Server.GameObjects.MapSystem>();
            var mimicSys = entMan.System<MimicSystem>();
            var entityStorage = entMan.System<SharedEntityStorageSystem>();
            var stationSys = entMan.System<StationSystem>();
            var ticker = entMan.System<GameTicker>();

            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            var platingId = tileDefMan["Plating"].TileId;
            for (var x = -2; x <= 6; x++)
            {
                for (var y = -2; y <= 4; y++)
                {
                    mapSys.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(platingId));
                }
            }

            stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [grid.Owner]);

            prime = entMan.SpawnEntity("FishMobMimicPrime", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
            var primeComp = entMan.GetComponent<MimicComponent>(prime);

            // Запертый шкафчик нельзя выбирать целью, заменять мимиком или вытряхивать.
            lockedLocker = entMan.SpawnEntity("LockerSteel", new EntityCoordinates(grid.Owner, 1.5f, 0.5f));
            var secretItem = entMan.SpawnEntity("Crowbar", new EntityCoordinates(grid.Owner, 1.5f, 0.5f));
            entityStorage.Insert(secretItem, lockedLocker);
            lockedReproduceResult = mimicSys.DoReproduce((prime, primeComp), lockedLocker);

            // Критичные структуры, открытые и занятые хранилища, стелс-коробка и проклятый шкаф должны исключаться.
            grille = entMan.SpawnEntity("Grille", new EntityCoordinates(grid.Owner, 0.5f, 1.5f));
            window = entMan.SpawnEntity("Window", new EntityCoordinates(grid.Owner, 0.5f, 2.5f));
            smes = entMan.SpawnEntity("SMESBasic", new EntityCoordinates(grid.Owner, 2.5f, 1.5f));
            comms = entMan.SpawnEntity("ComputerComms", new EntityCoordinates(grid.Owner, 2.5f, 2.5f));
            analyzer = entMan.SpawnEntity("MachineArtifactAnalyzer", new EntityCoordinates(grid.Owner, 3.5f, 2.5f));
            morgue = entMan.SpawnEntity("Morgue", new EntityCoordinates(grid.Owner, 3.5f, 1.5f));
            wallCloset = entMan.SpawnEntity("ClosetWall", new EntityCoordinates(grid.Owner, 3.5f, 0.5f));
            artifactContainer = entMan.SpawnEntity("CrateArtifactContainer", new EntityCoordinates(grid.Owner, 4.5f, 1.5f));
            woodenGrave = entMan.SpawnEntity("CrateWoodenGrave", new EntityCoordinates(grid.Owner, 4.5f, 2.5f));
            stoneGrave = entMan.SpawnEntity("CrateStoneGrave", new EntityCoordinates(grid.Owner, 5.5f, 1.5f));

            openCrate = entMan.SpawnEntity("CrateGenericSteel", new EntityCoordinates(grid.Owner, 5.5f, 2.5f));
            entityStorage.OpenStorage(openCrate);

            stealthBox = entMan.SpawnEntity("StealthBox", new EntityCoordinates(grid.Owner, 5.5f, 0.5f));
            cursedCloset = entMan.SpawnEntity("ClosetCursed", new EntityCoordinates(grid.Owner, 6.5f, 0.5f));

            occupiedCrate = entMan.SpawnEntity("CrateGenericSteel", new EntityCoordinates(grid.Owner, 6.5f, 1.5f));
            var hidingHuman = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid.Owner, 6.5f, 1.5f));
            entityStorage.Insert(hidingHuman, occupiedCrate);

            // Если в закрытом ящике есть неудаляемый предмет, отказ DoReproduce не должен вытряхивать остальные предметы на пол.
            unremoveableCrate = entMan.SpawnEntity("CrateGenericSteel", new EntityCoordinates(grid.Owner, 1.5f, 1.5f));
            normalItemInUnremoveableCrate = entMan.SpawnEntity("Crowbar", new EntityCoordinates(grid.Owner, 1.5f, 1.5f));
            unremoveableItem = entMan.SpawnEntity("Crowbar", new EntityCoordinates(grid.Owner, 1.5f, 1.5f));
            entMan.AddComponent<UnremoveableComponent>(unremoveableItem);
            entityStorage.Insert(normalItemInUnremoveableCrate, unremoveableCrate);
            entityStorage.Insert(unremoveableItem, unremoveableCrate);
            unremoveableReproduceResult = mimicSys.DoReproduce((prime, primeComp), unremoveableCrate);
            var unremoveableStorage = entMan.GetComponent<EntityStorageComponent>(unremoveableCrate);
            normalItemStillInsideUnremoveableCrate = unremoveableStorage.Contents.Contains(normalItemInUnremoveableCrate);

            vending = entMan.SpawnEntity("VendingMachineCola", new EntityCoordinates(grid.Owner, 4.5f, 0.5f));
            vendingValidBeforeRule = mimicSys.IsValidMimicTarget(vending);

            // Ящик за стеной в пределах ReproduceRadius не должен быть доступен для размножения и маскировки.
            entMan.SpawnEntity("WallSolid", new EntityCoordinates(grid.Owner, -0.5f, 0.5f));
            crateBehindWall = entMan.SpawnEntity("CrateGenericSteel", new EntityCoordinates(grid.Owner, -1.5f, 0.5f));
            crateValidBeforeRule = mimicSys.IsValidMimicTarget(crateBehindWall);
            canDisguiseBehindWall = mimicSys.CanDisguise(prime, crateBehindWall);
            canReproduceBehindWall = mimicSys.CanReproduce((prime, primeComp), out candidatesBehindWall);
            doReproduceBehindWall = mimicSys.DoReproduce((prime, primeComp), crateBehindWall);

            // Правило MobReplacementRule должно пропускать запрещённые цели и спавнить 1 Прайма + обычных мимиков в маскировке.
            var existingMimics = new HashSet<EntityUid>();
            var beforeQuery = entMan.EntityQueryEnumerator<MimicComponent>();
            while (beforeQuery.MoveNext(out var uid, out _))
                existingMimics.Add(uid);

            mimicsBeforeRule = existingMimics.Count;
            ruleStarted = ticker.StartGameRule(MimicVendorRuleId);

            var afterQuery = entMan.EntityQueryEnumerator<MimicComponent>();
            while (afterQuery.MoveNext(out var uid, out var comp))
            {
                if (existingMimics.Contains(uid))
                    continue;

                if (comp.IsPrime)
                    spawnedPrimeCount++;
                else
                    spawnedLesserCount++;

                if (comp.DisguiseProto != null)
                    spawnedDisguisedCount++;
            }
        });

        await server.WaitAssertion(() =>
        {
            var mimicSys = entMan.System<MimicSystem>();
            var lockSys = entMan.System<LockSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(lockSys.IsLocked(lockedLocker), Is.True);
                Assert.That(mimicSys.IsValidMimicTarget(lockedLocker), Is.False);
                Assert.That(lockedReproduceResult, Is.False);
                Assert.That(entMan.Deleted(lockedLocker), Is.False);

                Assert.That(mimicSys.IsValidMimicTarget(grille), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(window), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(smes), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(comms), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(analyzer), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(morgue), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(wallCloset), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(artifactContainer), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(woodenGrave), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(stoneGrave), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(openCrate), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(stealthBox), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(cursedCloset), Is.False);
                Assert.That(mimicSys.IsValidMimicTarget(occupiedCrate), Is.False);
                Assert.That(vendingValidBeforeRule, Is.True);

                Assert.That(unremoveableReproduceResult, Is.False);
                Assert.That(entMan.Deleted(unremoveableCrate), Is.False);
                Assert.That(entMan.Deleted(unremoveableItem), Is.False);
                Assert.That(normalItemStillInsideUnremoveableCrate, Is.True);

                Assert.That(crateValidBeforeRule, Is.True);
                Assert.That(canDisguiseBehindWall, Is.False);
                Assert.That(canReproduceBehindWall, Is.False);
                Assert.That(candidatesBehindWall, Does.Not.Contain(crateBehindWall));
                Assert.That(candidatesBehindWall, Does.Not.Contain(unremoveableCrate));
                Assert.That(doReproduceBehindWall, Is.False);

                Assert.That(ruleStarted, Is.True);
                Assert.That(spawnedPrimeCount, Is.EqualTo(1));
                Assert.That(spawnedLesserCount, Is.EqualTo(1));
                Assert.That(spawnedDisguisedCount, Is.EqualTo(2));
                Assert.That(entMan.Count<MimicComponent>(), Is.EqualTo(mimicsBeforeRule + 2));
                Assert.That(entMan.Deleted(morgue), Is.False);
                Assert.That(entMan.Deleted(wallCloset), Is.False);
                Assert.That(entMan.Deleted(artifactContainer), Is.False);
                Assert.That(entMan.Deleted(woodenGrave), Is.False);
                Assert.That(entMan.Deleted(stoneGrave), Is.False);
                Assert.That(entMan.Deleted(openCrate), Is.False);
                Assert.That(entMan.Deleted(stealthBox), Is.False);
                Assert.That(entMan.Deleted(cursedCloset), Is.False);
                Assert.That(entMan.Deleted(occupiedCrate), Is.False);
                Assert.That(entMan.Deleted(unremoveableCrate), Is.False);
                Assert.That(entMan.Deleted(vending), Is.True);
                Assert.That(entMan.Deleted(crateBehindWall), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Mimic_ArmedAndUnarmedPounce_HandlesDamageParalyzeStopAndGuards()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();

        MapId mapId = default;
        EntityUid mimic = default;
        EntityUid human = default;
        EntityUid friendlyMimic = default;
        InteractHandEvent incapacitatedInteract = default!;
        bool unarmedHitConsumedBefore = default;
        bool hitConsumedAfterStopThrow = default;
        bool isParalyzedAfterUnarmedThrow = default;
        bool failedJumpResult = true;
        bool hitConsumedAfterFailedJump = false;
        bool weightlessJumpResult = false;
        Vector2 velocityAfterWeightlessJump = Vector2.Zero;
        Angle rotationAfterJump = Angle.Zero;
        FixedPoint2 friendlyDamageAfterArmedHit = FixedPoint2.Zero;
        bool friendlyHitConsumed = true;
        FixedPoint2 humanDamageAfterFirstArmedHit = FixedPoint2.Zero;
        FixedPoint2 humanDamageAfterSecondArmedHit = FixedPoint2.Zero;
        bool humanStunnedAfterArmedHit = false;
        bool mimicStillThrownAfterArmedHit = true;
        Vector2 mimicVelocityAfterArmedHit = Vector2.One;
        bool hitConsumedAfterArmedHit = false;

        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<Robust.Server.GameObjects.MapSystem>();
            var mobStateSys = entMan.System<MobStateSystem>();
            var mimicSys = entMan.System<MimicSystem>();
            var physicsSys = entMan.System<SharedPhysicsSystem>();
            var damageable = entMan.System<DamageableSystem>();

            mapSys.CreateMap(out mapId);
            mimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(0, 0, mapId));
            human = entMan.SpawnEntity("MobHuman", new MapCoordinates(1, 0, mapId));
            friendlyMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(0, 2, mapId));

            var mimicComp = entMan.GetComponent<MimicComponent>(mimic);
            unarmedHitConsumedBefore = mimicComp.PounceHitConsumed;

            // Случайный бросок не должен наносить урон/оглушение прыжка.
            var thrownComp = entMan.EnsureComponent<ThrownItemComponent>(mimic);
            var hitEv = new ThrowDoHitEvent(mimic, human, thrownComp);
            entMan.EventBus.RaiseLocalEvent(mimic, ref hitEv);
            isParalyzedAfterUnarmedThrow = entMan.HasComponent<StunnedComponent>(human);

            // После окончания прыжка (StopThrowEvent) флаг снова закрывается.
            mimicComp.PounceHitConsumed = false;
            var stopEv = new StopThrowEvent(mimic);
            entMan.EventBus.RaiseLocalEvent(mimic, ref stopEv);
            hitConsumedAfterStopThrow = mimicComp.PounceHitConsumed;

            // Неудачный TryThrow (например, статическое тело) не должен оставлять PounceHitConsumed открытым.
            var physics = entMan.GetComponent<PhysicsComponent>(mimic);
            var originalBodyType = physics.BodyType;
            physicsSys.SetBodyType(mimic, BodyType.Static, body: physics);
            failedJumpResult = mimicSys.DoJump((mimic, mimicComp), new Vector2(2f, 0f));
            hitConsumedAfterFailedJump = mimicComp.PounceHitConsumed;
            physicsSys.SetBodyType(mimic, originalBodyType, body: physics);

            // Прыжок в невесомости должен толкать мимика вперёд без обратной отдачи и без вращения спрайта.
            weightlessJumpResult = mimicSys.DoJump((mimic, mimicComp), new Vector2(2f, 0f));
            velocityAfterWeightlessJump = physics.LinearVelocity;
            rotationAfterJump = entMan.GetComponent<TransformComponent>(mimic).LocalRotation;

            // Вооружённый прыжок должен игнорировать дружественных мимиков, наносить урон/паралич живой цели, останавливать полёт и не срабатывать повторно.
            var activeThrown = entMan.GetComponent<ThrownItemComponent>(mimic);
            var friendlyHitEv = new ThrowDoHitEvent(mimic, friendlyMimic, activeThrown);
            entMan.EventBus.RaiseLocalEvent(mimic, ref friendlyHitEv);
            friendlyDamageAfterArmedHit = damageable.GetTotalDamage(friendlyMimic);
            friendlyHitConsumed = mimicComp.PounceHitConsumed;

            var armedHitEv = new ThrowDoHitEvent(mimic, human, activeThrown);
            entMan.EventBus.RaiseLocalEvent(mimic, ref armedHitEv);
            humanDamageAfterFirstArmedHit = damageable.GetTotalDamage(human);
            humanStunnedAfterArmedHit = entMan.HasComponent<StunnedComponent>(human);
            mimicStillThrownAfterArmedHit = entMan.HasComponent<ThrownItemComponent>(mimic);
            mimicVelocityAfterArmedHit = physics.LinearVelocity;
            hitConsumedAfterArmedHit = mimicComp.PounceHitConsumed;

            var repeatArmedHitEv = new ThrowDoHitEvent(mimic, human, activeThrown);
            entMan.EventBus.RaiseLocalEvent(mimic, ref repeatArmedHitEv);
            humanDamageAfterSecondArmedHit = damageable.GetTotalDamage(human);

            // В недееспособном состоянии спящий мимик не перехватывает взаимодействие.
            mimicComp.IsDormant = true;
            mobStateSys.ChangeMobState(mimic, MobState.Critical);
            incapacitatedInteract = new InteractHandEvent(human, mimic);
            entMan.EventBus.RaiseLocalEvent(mimic, incapacitatedInteract);
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(unarmedHitConsumedBefore, Is.True);
                Assert.That(isParalyzedAfterUnarmedThrow, Is.False);
                Assert.That(hitConsumedAfterStopThrow, Is.True);
                Assert.That(failedJumpResult, Is.False);
                Assert.That(hitConsumedAfterFailedJump, Is.True);
                Assert.That(weightlessJumpResult, Is.True);
                Assert.That(velocityAfterWeightlessJump.X, Is.GreaterThan(0f));
                Assert.That(rotationAfterJump, Is.EqualTo(Angle.Zero));

                Assert.That(friendlyDamageAfterArmedHit, Is.EqualTo(FixedPoint2.Zero));
                Assert.That(friendlyHitConsumed, Is.False);
                Assert.That(humanDamageAfterFirstArmedHit, Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(humanStunnedAfterArmedHit, Is.True);
                Assert.That(mimicStillThrownAfterArmedHit, Is.False);
                Assert.That(mimicVelocityAfterArmedHit, Is.EqualTo(Vector2.Zero));
                Assert.That(hitConsumedAfterArmedHit, Is.True);
                Assert.That(humanDamageAfterSecondArmedHit, Is.EqualTo(humanDamageAfterFirstArmedHit));

                Assert.That(incapacitatedInteract.Handled, Is.False);
            });
        });

        await server.WaitPost(() =>
        {
            entMan.System<Robust.Server.GameObjects.MapSystem>().DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Mimic_AmbushEdgeCasesPullAndDevourHealing_WorkCorrectly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();

        MapId mapId = default;
        EntityUid devourMimic = default;
        EntityUid victim = default;
        bool dormantAfterCloseRangedHit = true;
        bool activeNpcAfterCloseRangedHit = false;
        ActionCooldown? cooldownAfterCloseRangedHit = null;
        bool dormantAfterFarRangedHit = true;
        bool activeNpcAfterFarRangedHit = false;
        ActionCooldown? cooldownAfterFarRangedHit = null;
        bool dormantAfterNullOriginDamage = true;
        bool activeNpcAfterNullOriginDamage = false;
        bool dormantAfterDeletedOriginHit = true;
        bool dormantAfterOwnMeleeHit = true;
        bool dormantAfterPull = true;
        bool stillPulledAfterAmbush = true;
        bool dormantRevivedHasActiveNpc = true;
        bool hasDoAfterOnCrit = true;
        bool hasDoAfterOnDead = false;
        bool victimInStomachAfterDevour = false;
        bool victimDeletedAfterDevour = true;
        FixedPoint2 ichorInBloodstreamAfterDevour = FixedPoint2.Zero;
        bool repeatDevourHandled = false;
        bool hasDoAfterOnRepeatDevour = true;
        bool victimReleasedAfterGib = false;

        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<Robust.Server.GameObjects.MapSystem>();
            var damageable = entMan.System<DamageableSystem>();
            var mobStateSys = entMan.System<MobStateSystem>();
            var pulling = entMan.System<PullingSystem>();

            mapSys.CreateMap(out mapId);
            var dmg = new DamageSpecifier { DamageDict = { ["Piercing"] = 5 } };

            // Ближний выстрел в пределах MaxJumpDistance пробуждает мимика и запускает засадный прыжок.
            var closeMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(0, 0, mapId));
            var closeShooter = entMan.SpawnEntity("MobHuman", new MapCoordinates(3, 0, mapId));
            damageable.TryChangeDamage(closeMimic, dmg, origin: closeShooter);
            var closeComp = entMan.GetComponent<MimicComponent>(closeMimic);
            dormantAfterCloseRangedHit = closeComp.IsDormant;
            activeNpcAfterCloseRangedHit = entMan.HasComponent<ActiveNPCComponent>(closeMimic);
            cooldownAfterCloseRangedHit = entMan.GetComponent<ActionComponent>(closeComp.JumpActionEntity!.Value).Cooldown;

            // Дальний выстрел вне MaxJumpDistance пробуждает мимика, но не тратит кулдаун прыжка впустую.
            var farMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(0, 10, mapId));
            var farShooter = entMan.SpawnEntity("MobHuman", new MapCoordinates(15, 10, mapId));
            damageable.TryChangeDamage(farMimic, dmg, origin: farShooter);
            var farComp = entMan.GetComponent<MimicComponent>(farMimic);
            dormantAfterFarRangedHit = farComp.IsDormant;
            activeNpcAfterFarRangedHit = entMan.HasComponent<ActiveNPCComponent>(farMimic);
            cooldownAfterFarRangedHit = entMan.GetComponent<ActionComponent>(farComp.JumpActionEntity!.Value).Cooldown;

            // Урон без источника (огонь, взрыв, атмосфера) должен будить спящего мимика.
            var envMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(0, 20, mapId));
            damageable.TryChangeDamage(envMimic, dmg, origin: null);
            dormantAfterNullOriginDamage = entMan.GetComponent<MimicComponent>(envMimic).IsDormant;
            activeNpcAfterNullOriginDamage = entMan.HasComponent<ActiveNPCComponent>(envMimic);

            // Пробуждение засады с уже удалённой целью должно будить мимика без исключения.
            var deletedOriginMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(4, 0, mapId));
            var tempOrigin = entMan.SpawnEntity("MobHuman", new MapCoordinates(5, 0, mapId));
            entMan.DeleteEntity(tempOrigin);
            var deletedTargetInteract = new InteractHandEvent(tempOrigin, deletedOriginMimic);
            entMan.EventBus.RaiseLocalEvent(deletedOriginMimic, deletedTargetInteract);
            dormantAfterDeletedOriginHit = entMan.GetComponent<MimicComponent>(deletedOriginMimic).IsDormant;

            // Собственная атака мимика в ближнем бою снимает спящий режим засады.
            var meleeMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(6, 0, mapId));
            var meleeTarget = entMan.SpawnEntity("MobHuman", new MapCoordinates(7, 0, mapId));
            var meleeEv = new MeleeHitEvent([meleeTarget], meleeMimic, meleeMimic, dmg, Vector2.UnitX);
            entMan.EventBus.RaiseLocalEvent(meleeMimic, meleeEv);
            dormantAfterOwnMeleeHit = entMan.GetComponent<MimicComponent>(meleeMimic).IsDormant;

            // Попытка потянуть спящего мимика (Ctrl+Click / Pull) должна сбрасывать захват и запускать засаду.
            var pulledMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(6, 6, mapId));
            var puller = entMan.SpawnEntity("MobHuman", new MapCoordinates(6.5f, 6, mapId));
            pulling.TryStartPull(puller, pulledMimic);
            dormantAfterPull = entMan.GetComponent<MimicComponent>(pulledMimic).IsDormant;
            stillPulledAfterAmbush = entMan.GetComponent<PullableComponent>(pulledMimic).BeingPulled;

            // Возрождённый спящий мимик не должен активировать ИИ.
            var revivedDormantMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(8, 0, mapId));
            mobStateSys.ChangeMobState(revivedDormantMimic, MobState.Dead);
            mobStateSys.ChangeMobState(revivedDormantMimic, MobState.Alive);
            dormantRevivedHasActiveNpc = entMan.HasComponent<ActiveNPCComponent>(revivedDormantMimic);

            // Пожирание не должно запускаться на цели в Critical, должно работать на Dead, вводить Ichor в кровь и хранить труп до гиба.
            // Используем отдельного спящего мимика, чтобы ИИ не сдвинул его и не прервал DoAfter (BreakOnMove = true).
            devourMimic = entMan.SpawnEntity("FishMobMimic", new MapCoordinates(12, 0, mapId));
            victim = entMan.SpawnEntity("MobHuman", new MapCoordinates(12.5f, 0, mapId));
            mobStateSys.ChangeMobState(victim, MobState.Critical);
            var devourCritEv = new DevourActionEvent { Performer = devourMimic, Target = victim };
            entMan.EventBus.RaiseLocalEvent(devourMimic, devourCritEv);
            hasDoAfterOnCrit = entMan.TryGetComponent<DoAfterComponent>(devourMimic, out var doAfterComp) && doAfterComp.DoAfters.Count > 0;

            mobStateSys.ChangeMobState(victim, MobState.Dead);
            var devourDeadEv = new DevourActionEvent { Performer = devourMimic, Target = victim };
            entMan.EventBus.RaiseLocalEvent(devourMimic, devourDeadEv);
            hasDoAfterOnDead = entMan.TryGetComponent<DoAfterComponent>(devourMimic, out doAfterComp) && doAfterComp.DoAfters.Count > 0;
        });

        // Ждём завершения DoAfter пожирания (devourTime = 3с при 30 Гц = 90 тиков + запас).
        await pair.RunTicksSync(110);

        await server.WaitPost(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var gibbing = entMan.System<GibbingSystem>();
            var solutionContainer = entMan.System<SharedSolutionContainerSystem>();

            victimDeletedAfterDevour = entMan.Deleted(victim);
            victimInStomachAfterDevour = containers.TryGetContainer(devourMimic, DevourerComponent.StomachContainerId, out var stomach)
                && stomach.Contains(victim);

            if (entMan.TryGetComponent<BloodstreamComponent>(devourMimic, out var bloodstream)
                && solutionContainer.TryGetSolution(devourMimic, bloodstream.BloodSolutionName, out _, out var bloodSolution))
            {
                ichorInBloodstreamAfterDevour = bloodSolution.GetTotalPrototypeQuantity("Ichor");
            }

            // Повторное пожирание уже находящегося в желудке трупа должно отклоняться без запуска DoAfter.
            var repeatDevourEv = new DevourActionEvent { Performer = devourMimic, Target = victim };
            entMan.EventBus.RaiseLocalEvent(devourMimic, repeatDevourEv);
            repeatDevourHandled = repeatDevourEv.Handled;
            hasDoAfterOnRepeatDevour = entMan.TryGetComponent<DoAfterComponent>(devourMimic, out var repeatDoAfterComp)
                && repeatDoAfterComp.DoAfters.Count > 0;

            gibbing.Gib(devourMimic);
            victimReleasedAfterGib = !entMan.Deleted(victim)
                && (stomach == null || !stomach.Contains(victim));
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(dormantAfterCloseRangedHit, Is.False);
                Assert.That(activeNpcAfterCloseRangedHit, Is.True);
                Assert.That(cooldownAfterCloseRangedHit, Is.Not.Null);

                Assert.That(dormantAfterFarRangedHit, Is.False);
                Assert.That(activeNpcAfterFarRangedHit, Is.True);
                Assert.That(cooldownAfterFarRangedHit, Is.Null);

                Assert.That(dormantAfterNullOriginDamage, Is.False);
                Assert.That(activeNpcAfterNullOriginDamage, Is.True);

                Assert.That(dormantAfterDeletedOriginHit, Is.False);
                Assert.That(dormantAfterOwnMeleeHit, Is.False);
                Assert.That(dormantAfterPull, Is.False);
                Assert.That(stillPulledAfterAmbush, Is.False);
                Assert.That(dormantRevivedHasActiveNpc, Is.False);

                Assert.That(hasDoAfterOnCrit, Is.False);
                Assert.That(hasDoAfterOnDead, Is.True);
                Assert.That(victimDeletedAfterDevour, Is.False);
                Assert.That(victimInStomachAfterDevour, Is.True);
                Assert.That(ichorInBloodstreamAfterDevour, Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(repeatDevourHandled, Is.True);
                Assert.That(hasDoAfterOnRepeatDevour, Is.False);
                Assert.That(victimReleasedAfterGib, Is.True);
            });
        });

        await server.WaitPost(() =>
        {
            entMan.System<Robust.Server.GameObjects.MapSystem>().DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Mimic_ClientDisguiseVisualsAndPlayerMoveWake_WorkCorrectly()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var testMap = await pair.CreateTestMap();

        EntityUid mimic = default;
        EntityUid observer = default;
        bool dormantAfterPlayerMove = true;

        await server.WaitPost(() =>
        {
            var session = server.PlayerMan.Sessions.First();
            observer = server.EntMan.SpawnEntity("MobHuman", testMap.GridCoords);
            mimic = server.EntMan.SpawnEntity("FishMobMimicPrime", testMap.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, observer);

            var mimicSys = server.EntMan.System<MimicSystem>();
            var comp = server.EntMan.GetComponent<MimicComponent>(mimic);
            mimicSys.ApplyDisguise((mimic, comp), "VendingMachineCola");
        });

        // Ждём синхронизацию сущности и состояния DisguiseProto на клиент.
        await pair.RunTicksSync(10);

        var clientMimic = pair.ToClientUid(mimic);

        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(clientMimic);

            Assert.Multiple(() =>
            {
                Assert.That(spriteSys.TryGetLayer((clientMimic, sprite), VendingMachineVisualLayers.BaseUnshaded, out var unshadedLayer, false), Is.True);
                Assert.That(unshadedLayer!.Visible, Is.True);
                Assert.That(spriteSys.LayerMapTryGet((clientMimic, sprite), VendingMachineVisualLayers.BaseUnshaded, out var unshadedIdx, false), Is.True);
                Assert.That(spriteSys.LayerGetRsiState((clientMimic, sprite), unshadedIdx).Name, Is.EqualTo("normal-unshaded"));

                Assert.That(spriteSys.TryGetLayer((clientMimic, sprite), WiresVisualLayers.MaintenancePanel, out var panelLayer, false), Is.True);
                Assert.That(panelLayer!.Visible, Is.False);
            });
        });

        // Пробуждение мимика (изменение IsDormant без смены DisguiseProto) не должно сбрасывать маскировку.
        await server.WaitPost(() =>
        {
            var mimicSys = server.EntMan.System<MimicSystem>();
            var comp = server.EntMan.GetComponent<MimicComponent>(mimic);
            mimicSys.WakeUp((mimic, comp));
        });

        // Ждём доставку IsDormant = false на клиент.
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(clientMimic);

            Assert.That(spriteSys.TryGetLayer((clientMimic, sprite), VendingMachineVisualLayers.BaseUnshaded, out var unshadedLayer, false), Is.True);
            Assert.That(unshadedLayer!.Visible, Is.True);
        });

        await server.WaitPost(() =>
        {
            var mimicSys = server.EntMan.System<MimicSystem>();
            var comp = server.EntMan.GetComponent<MimicComponent>(mimic);
            mimicSys.ApplyDisguise((mimic, comp), "CrateGenericSteel");
        });

        // Ждём доставку обновлённого DisguiseProto (ящик) на клиент.
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(clientMimic);

            Assert.That(spriteSys.TryGetLayer((clientMimic, sprite), PaperLabelVisuals.Layer, out var paperLayer, false), Is.True);
            Assert.That(paperLayer!.Visible, Is.False);
        });

        await server.WaitPost(() =>
        {
            var mimicSys = server.EntMan.System<MimicSystem>();
            var comp = server.EntMan.GetComponent<MimicComponent>(mimic);
            mimicSys.ApplyDisguise((mimic, comp), "LockerBooze");
        });

        // Ждём доставку обновлённого DisguiseProto (незапертый шкаф) на клиент.
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(clientMimic);

            Assert.Multiple(() =>
            {
                Assert.That(spriteSys.LayerMapTryGet((clientMimic, sprite), StorageVisualLayers.Base, out var baseIdx, false), Is.True);
                Assert.That(spriteSys.LayerGetRsiState((clientMimic, sprite), baseIdx).Name, Is.EqualTo("cabinet"));

                Assert.That(spriteSys.TryGetLayer((clientMimic, sprite), StorageVisualLayers.Door, out var doorLayer, false), Is.True);
                Assert.That(doorLayer!.Visible, Is.True);
                Assert.That(spriteSys.LayerMapTryGet((clientMimic, sprite), StorageVisualLayers.Door, out var doorIdx, false), Is.True);
                Assert.That(spriteSys.LayerGetRsiState((clientMimic, sprite), doorIdx).Name, Is.EqualTo("cabinet_door"));

                Assert.That(spriteSys.TryGetLayer((clientMimic, sprite), LockVisualLayers.Lock, out var lockLayer, false), Is.True);
                Assert.That(lockLayer!.Visible, Is.True);
                Assert.That(spriteSys.LayerMapTryGet((clientMimic, sprite), LockVisualLayers.Lock, out var lockIdx, false), Is.True);
                Assert.That(spriteSys.LayerGetRsiState((clientMimic, sprite), lockIdx).Name, Is.EqualTo("unlocked"));
            });
        });

        // Сброс DisguiseProto в null должен возвращать базовый спрайт мимика без слоёв шкафа.
        await server.WaitPost(() =>
        {
            var comp = server.EntMan.GetComponent<MimicComponent>(mimic);
            comp.DisguiseProto = null;
            server.EntMan.Dirty(mimic, comp);
        });

        // Ждём доставку сброса DisguiseProto на клиент.
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(clientMimic);

            Assert.That(spriteSys.LayerExists((clientMimic, sprite), LockVisualLayers.Lock), Is.False);
            Assert.That(spriteSys.LayerExists((clientMimic, sprite), StorageVisualLayers.Door), Is.False);
        });

        // Спящий мимик под управлением игрока должен выходить из режима засады при перемещении по гриду.
        await server.WaitPost(() =>
        {
            var session = server.PlayerMan.Sessions.First();
            var xformSys = server.EntMan.System<SharedTransformSystem>();
            var comp = server.EntMan.GetComponent<MimicComponent>(mimic);
            comp.IsDormant = true;
            server.EntMan.Dirty(mimic, comp);

            server.PlayerMan.SetAttachedEntity(session, mimic);
            var currentCoords = server.EntMan.GetComponent<TransformComponent>(mimic).Coordinates;
            xformSys.SetCoordinates(mimic, currentCoords.Offset(new Vector2(0.5f, 0f)));
            dormantAfterPlayerMove = comp.IsDormant;
            server.PlayerMan.SetAttachedEntity(session, observer);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(dormantAfterPlayerMove, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VoiceMask_InnateWornAndPocket_KeepIndependentVoices()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();

        MapId mapId = default;
        bool pocketEquipped = false;
        string voiceWithInactiveWornMask = string.Empty;
        string voiceWithActivePocketMask = string.Empty;
        string voiceWithActiveWornMask = string.Empty;
        string wornMaskerVoiceAfterInnateChange = string.Empty;
        string wornMaskerVoiceAfterPocketChange = string.Empty;

        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<Robust.Server.GameObjects.MapSystem>();
            var inventory = entMan.System<InventorySystem>();

            mapSys.CreateMap(out mapId);
            var coords = new MapCoordinates(0, 0, mapId);

            var human = entMan.SpawnEntity("MobHuman", coords);
            var jumpsuit = entMan.SpawnEntity("ClothingUniformJumpsuitColorGrey", coords);
            inventory.TryEquip(human, jumpsuit, "jumpsuit", silent: true, force: true);

            var innateMask = entMan.EnsureComponent<VoiceMaskComponent>(human);
            innateMask.IsInnate = true;
            innateMask.Active = true;
            innateMask.VoiceId = "Charlotte";

            var maskItem = entMan.SpawnEntity("ClothingMaskGasVoiceChameleon", coords);
            inventory.TryEquip(human, maskItem, "mask", silent: true, force: true);

            // Задаём голос на надетой маске (она пока выключена), затем меняем врождённый голос.
            entMan.EventBus.RaiseLocalEvent(maskItem, new VoiceMaskChangeVoiceMessage("Voljin") { Actor = human });
            entMan.EventBus.RaiseLocalEvent(human, new VoiceMaskChangeVoiceMessage("Charlotte") { Actor = human });

            wornMaskerVoiceAfterInnateChange = entMan.GetComponent<VoiceMaskerComponent>(human).VoiceId;

            var inactiveEv = new TransformSpeakerVoiceEvent(human, "Default");
            entMan.EventBus.RaiseLocalEvent(human, inactiveEv);
            voiceWithInactiveWornMask = inactiveEv.VoiceId.Id;

            // Активная маска в кармане не должна перекрывать врождённый голос, а смена голоса на ней не должна менять VoiceMaskerComponent надетой маски.
            var pocketMask = entMan.SpawnEntity("ClothingMaskGasVoiceChameleon", coords);
            var pocketMaskComp = entMan.GetComponent<VoiceMaskComponent>(pocketMask);
            pocketMaskComp.Active = true;
            pocketMaskComp.VoiceId = "Voljin";
            pocketEquipped = inventory.TryEquip(human, pocketMask, "pocket1", silent: true, force: true);

            entMan.EventBus.RaiseLocalEvent(pocketMask, new VoiceMaskChangeVoiceMessage("Charlotte") { Actor = human });
            wornMaskerVoiceAfterPocketChange = entMan.GetComponent<VoiceMaskerComponent>(human).VoiceId;

            var pocketEv = new TransformSpeakerVoiceEvent(human, "Default");
            entMan.EventBus.RaiseLocalEvent(human, pocketEv);
            voiceWithActivePocketMask = pocketEv.VoiceId.Id;

            // При включении надетой маски должен использоваться её собственный голос, не перезаписанный врождённым или карманной маской.
            entMan.EventBus.RaiseLocalEvent(maskItem, new VoiceMaskToggleMessage { Actor = human });
            var activeEv = new TransformSpeakerVoiceEvent(human, "Default");
            entMan.EventBus.RaiseLocalEvent(human, activeEv);
            voiceWithActiveWornMask = activeEv.VoiceId.Id;
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(wornMaskerVoiceAfterInnateChange, Is.EqualTo("Voljin"));
                Assert.That(wornMaskerVoiceAfterPocketChange, Is.EqualTo("Voljin"));
                Assert.That(voiceWithInactiveWornMask, Is.EqualTo("Charlotte"));
                Assert.That(pocketEquipped, Is.True);
                Assert.That(voiceWithActivePocketMask, Is.EqualTo("Charlotte"));
                Assert.That(voiceWithActiveWornMask, Is.EqualTo("Voljin"));
            });
        });

        await server.WaitPost(() =>
        {
            entMan.System<Robust.Server.GameObjects.MapSystem>().DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }
}
