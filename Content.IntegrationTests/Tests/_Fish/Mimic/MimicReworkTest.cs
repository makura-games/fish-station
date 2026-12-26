using Content.Server._Fish.Mimic;
using Content.Server._Sunrise.TTS;
using Content.Server.GameTicking;
using Content.Server.NPC.HTN;
using Content.Server.Station.Systems;
using Content.Shared._Fish.Mimic;
using Content.Shared._Sunrise.TTS;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Devour;
using Content.Shared.Devour.Components;
using Content.Shared.DoAfter;
using Content.Shared.NameIdentifier;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Lock;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.Roles;
using Content.Shared.Speech;
using Content.Shared.Station;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.VoiceMask;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Mimic;

[TestFixture]
public sealed class MimicReworkTest
{
    private static readonly EntProtoId MimicVendorRuleId = "MimicVendorRule";

    [Test]
    public async Task TestMimicPrototypesAndAbilities()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();

        try
        {
            await server.WaitAssertion(() =>
            {
                ProtoId<AntagPrototype> mimicAntagId = "Mimic";
                Assert.That(protoMan.TryIndex(mimicAntagId, out var antagProto), Is.True);
                Assert.That(antagProto!.Antagonist, Is.True);

                EntProtoId mimicRuleId = "MimicVendorRule";
                Assert.That(protoMan.HasIndex(mimicRuleId), Is.True);

                var mapData = entMan.System<Robust.Server.GameObjects.MapSystem>();
                mapData.CreateMap(out var mapId);
                mapData.CreateMap(out var otherMapId);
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
                    Assert.That(voiceMask.OverrideIdentity, Is.False);
                    Assert.That(entMan.TryGetComponent<SpeechComponent>(prime, out var primeSpeech), Is.True);
                    Assert.That(primeSpeech!.Enabled, Is.True);
                    Assert.That(entMan.TryGetComponent<SpeechComponent>(lesser, out var lesserSpeech), Is.True);
                    Assert.That(lesserSpeech!.Enabled, Is.True);
                    Assert.That(entMan.TryGetComponent<TTSComponent>(prime, out var primeTts), Is.True);
                    Assert.That(primeTts!.VoicePrototypeId, Is.Not.Null);
                    Assert.That(entMan.TryGetComponent<MeleeWeaponComponent>(lesser, out var lesserMelee), Is.True);
                    Assert.That(lesserMelee!.Animation.Id, Is.EqualTo("WeaponArcBite"));
                });

                // Проверяем, что мимики могут говорить, а врождённая VoiceMask меняет TTS-голос без подмены видимого имени
                var actionBlocker = entMan.System<ActionBlockerSystem>();
                Assert.That(actionBlocker.CanSpeak(prime), Is.True);
                Assert.That(actionBlocker.CanSpeak(lesser), Is.True);

                var initialVoice = entMan.GetComponent<TTSComponent>(prime).VoicePrototypeId!.Value;
                entMan.EventBus.RaiseLocalEvent(prime, new VoiceMaskChangeVoiceMessage("Charlotte") { Actor = prime });
                var voiceInactiveEv = new TransformSpeakerVoiceEvent(prime, initialVoice);
                entMan.EventBus.RaiseLocalEvent(prime, voiceInactiveEv);
                Assert.That(voiceInactiveEv.VoiceId, Is.EqualTo(initialVoice));

                entMan.EventBus.RaiseLocalEvent(prime, new VoiceMaskToggleMessage { Actor = prime });
                var voiceActiveEv = new TransformSpeakerVoiceEvent(prime, initialVoice);
                entMan.EventBus.RaiseLocalEvent(prime, voiceActiveEv);
                Assert.That(voiceActiveEv.VoiceId.Id, Is.EqualTo("Charlotte"));

                var seeIdentityEv = new SeeIdentityAttemptEvent();
                entMan.EventBus.RaiseLocalEvent(prime, seeIdentityEv);
                Assert.That(seeIdentityEv.NameOverride, Is.Null);

                var mimicSys = entMan.System<MimicSystem>();
                var xformSys = entMan.System<SharedTransformSystem>();
                var mobStateSys = entMan.System<MobStateSystem>();

                // Прыжок с нулевым вектором или на другую карту должен отклоняться без пробуждения и без запуска кулдауна
                var jumpOnSelfEv = new MimicJumpActionEvent
                {
                    Performer = prime,
                    Target = xformSys.GetMoverCoordinates(prime),
                };
                entMan.EventBus.RaiseLocalEvent(prime, jumpOnSelfEv);
                Assert.That(jumpOnSelfEv.Handled, Is.False);
                Assert.That(mimicSys.TryJump(prime, new MapCoordinates(5, 5, otherMapId)), Is.False);
                Assert.That(entMan.GetComponent<MimicComponent>(prime).IsDormant, Is.True);
                Assert.That(entMan.GetComponent<ActionComponent>(entMan.GetComponent<MimicComponent>(prime).JumpActionEntity!.Value).Cooldown, Is.Null);

                // Проверяем пробуждение засады при взаимодействии рукой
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

                // Проверяем маскировку и размножение Прайм-мимика на ближайшем ящике с предметом внутри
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
                Assert.That(entMan.HasComponent<NameIdentifierComponent>(prime), Is.False);
                Assert.That(entMan.GetComponent<MetaDataComponent>(prime).EntityName, Is.EqualTo(entMan.GetComponent<MetaDataComponent>(crate).EntityName));

                // Маскировка под слишком далёкий объект должна отклоняться даже при прямом вызове API
                var farCrate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(10, 10, mapId));
                Assert.That(mimicSys.TryDisguise(prime, farCrate), Is.False);

                var reproduceEv = new MimicReproduceActionEvent { Performer = prime };
                entMan.EventBus.RaiseLocalEvent(prime, reproduceEv);
                Assert.That(reproduceEv.Handled, Is.True);

                Assert.That(primeMimic.ReproduceSpawnedCount, Is.EqualTo(1));
                Assert.That(entMan.Deleted(crate), Is.True);
                Assert.That(entMan.Deleted(itemInside), Is.False);

                // Размножение должно отменяться без удаления хранилища и увеличения счётчика, если внутри остался неудаляемый предмет
                var lockedCrate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(1, 2, mapId));
                var unremoveableItem = entMan.SpawnEntity("Crowbar", new MapCoordinates(1, 2, mapId));
                entMan.AddComponent<UnremoveableComponent>(unremoveableItem);
                entityStorage.Insert(unremoveableItem, lockedCrate);

                Assert.That(mimicSys.DoReproduce((prime, primeMimic), lockedCrate), Is.False);
                Assert.That(entMan.Deleted(lockedCrate), Is.False);
                Assert.That(entMan.Deleted(unremoveableItem), Is.False);
                Assert.That(primeMimic.ReproduceSpawnedCount, Is.EqualTo(1));

                // При отсоединении игрока спящий мимик остаётся неактивным, а бодрствующий живой мимик включает враждебный ИИ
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

                // Мимик в критическом состоянии (Critical) не должен будить ИИ и использовать способности
                mobStateSys.ChangeMobState(awakeMimic, MobState.Critical);
                entMan.EventBus.RaiseLocalEvent(awakeMimic, new PlayerDetachedEvent(awakeMimic, null!));
                Assert.That(entMan.HasComponent<ActiveNPCComponent>(awakeMimic), Is.False);
                Assert.That(entMan.GetComponent<HTNComponent>(awakeMimic).Enabled, Is.False);

                var validNearbyCrate = entMan.SpawnEntity("CrateGenericSteel", new MapCoordinates(1, 0, mapId));
                mobStateSys.ChangeMobState(prime, MobState.Critical);
                Assert.Multiple(() =>
                {
                    Assert.That(mimicSys.CanJump(prime, new MapCoordinates(1, 0, mapId), out _), Is.False);
                    Assert.That(mimicSys.CanDisguise(prime, validNearbyCrate), Is.False);
                    Assert.That(mimicSys.CanReproduce(prime, out _), Is.False);
                    Assert.That(mimicSys.DoReproduce((prime, primeMimic), validNearbyCrate), Is.False);
                });
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }

    [Test]
    public async Task TestMimicTargetRestrictionsAndObstruction()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
        });
        var server = pair.Server;

        var entMan = server.ResolveDependency<IEntityManager>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        try
        {
            await server.WaitAssertion(() =>
            {
                var mapSys = entMan.System<Robust.Server.GameObjects.MapSystem>();
                var mimicSys = entMan.System<MimicSystem>();
                var entityStorage = entMan.System<SharedEntityStorageSystem>();
                var lockSys = entMan.System<LockSystem>();
                var stationSys = entMan.System<StationSystem>();
                var ticker = entMan.System<GameTicker>();

                mapSys.CreateMap(out var mapId);
                var grid = mapSys.CreateGridEntity(mapId);
                var platingId = tileDefMan["Plating"].TileId;
                for (var x = -2; x <= 5; x++)
                {
                    for (var y = -2; y <= 4; y++)
                    {
                        mapSys.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(platingId));
                    }
                }

                stationSys.InitializeNewStation(
                    new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                    [grid.Owner]);

                var prime = entMan.SpawnEntity("FishMobMimicPrimeFish", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
                var primeComp = entMan.GetComponent<MimicComponent>(prime);

                // Запертый шкафчик нельзя выбирать целью, заменять мимиком или вытряхивать
                var lockedLocker = entMan.SpawnEntity("LockerSteel", new EntityCoordinates(grid.Owner, 1.5f, 0.5f));
                var secretItem = entMan.SpawnEntity("Crowbar", new EntityCoordinates(grid.Owner, 1.5f, 0.5f));
                entityStorage.Insert(secretItem, lockedLocker);
                Assert.That(lockSys.IsLocked(lockedLocker), Is.True);
                Assert.That(mimicSys.IsValidMimicTarget(lockedLocker), Is.False);
                Assert.That(mimicSys.DoReproduce((prime, primeComp), lockedLocker), Is.False);
                Assert.That(entMan.Deleted(lockedLocker), Is.False);
                Assert.That(lockSys.IsLocked(lockedLocker), Is.True);

                // Критичные структуры, настенные шкафы, спец-хранилища, могилы, контейнеры артефактов и запитанные машины должны исключаться
                var grille = entMan.SpawnEntity("Grille", new EntityCoordinates(grid.Owner, 0.5f, 1.5f));
                var window = entMan.SpawnEntity("Window", new EntityCoordinates(grid.Owner, 0.5f, 2.5f));
                var smes = entMan.SpawnEntity("SMESBasic", new EntityCoordinates(grid.Owner, 2.5f, 1.5f));
                var comms = entMan.SpawnEntity("ComputerComms", new EntityCoordinates(grid.Owner, 2.5f, 2.5f));
                var analyzer = entMan.SpawnEntity("MachineArtifactAnalyzer", new EntityCoordinates(grid.Owner, 3.5f, 2.5f));
                var morgue = entMan.SpawnEntity("Morgue", new EntityCoordinates(grid.Owner, 3.5f, 1.5f));
                var wallCloset = entMan.SpawnEntity("ClosetWall", new EntityCoordinates(grid.Owner, 3.5f, 0.5f));
                var artifactContainer = entMan.SpawnEntity("CrateArtifactContainer", new EntityCoordinates(grid.Owner, 4.5f, 1.5f));
                var woodenGrave = entMan.SpawnEntity("CrateWoodenGrave", new EntityCoordinates(grid.Owner, 4.5f, 2.5f));
                var stoneGrave = entMan.SpawnEntity("CrateStoneGrave", new EntityCoordinates(grid.Owner, 5.5f, 1.5f));
                var vending = entMan.SpawnEntity("VendingMachineCola", new EntityCoordinates(grid.Owner, 4.5f, 0.5f));

                Assert.Multiple(() =>
                {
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
                    Assert.That(mimicSys.IsValidMimicTarget(vending), Is.True);
                });

                // Ящик за стеной в пределах ReproduceRadius не должен быть доступен для размножения и маскировки
                entMan.SpawnEntity("WallSolid", new EntityCoordinates(grid.Owner, -0.5f, 0.5f));
                var crateBehindWall = entMan.SpawnEntity("CrateGenericSteel", new EntityCoordinates(grid.Owner, -1.5f, 0.5f));
                Assert.That(mimicSys.IsValidMimicTarget(crateBehindWall), Is.True);
                Assert.That(mimicSys.CanDisguise(prime, crateBehindWall), Is.False);
                Assert.That(mimicSys.CanReproduce((prime, primeComp), out var candidates), Is.False);
                Assert.That(candidates, Does.Not.Contain(crateBehindWall));
                Assert.That(mimicSys.DoReproduce((prime, primeComp), crateBehindWall), Is.False);
                Assert.That(entMan.Deleted(crateBehindWall), Is.False);

                // Правило MobReplacementRule должно пропускать запертые шкафы и спец-хранилища, заменяя только валидные незапертые цели
                var beforeMimics = entMan.Count<MimicComponent>();
                Assert.That(ticker.StartGameRule(MimicVendorRuleId), Is.True);
                Assert.That(entMan.Count<MimicComponent>(), Is.EqualTo(beforeMimics + 2));
                Assert.That(entMan.Deleted(lockedLocker), Is.False);
                Assert.That(lockSys.IsLocked(lockedLocker), Is.True);
                Assert.That(entMan.Deleted(morgue), Is.False);
                Assert.That(entMan.Deleted(wallCloset), Is.False);
                Assert.That(entMan.Deleted(artifactContainer), Is.False);
                Assert.That(entMan.Deleted(woodenGrave), Is.False);
                Assert.That(entMan.Deleted(stoneGrave), Is.False);
                Assert.That(entMan.Deleted(vending), Is.True);
                Assert.That(entMan.Deleted(crateBehindWall), Is.True);
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }

    [Test]
    public async Task Mimic_IncapacitatedOrUnarmedThrow_DoesNotTriggerAmbushOrPounce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();

        EntityUid mimic = default;
        EntityUid human = default;
        InteractHandEvent incapacitatedInteract = default!;
        bool unarmedHitConsumedBefore = default;
        bool hitConsumedAfterStopThrow = default;
        bool isParalyzedAfterUnarmedThrow = default;

        try
        {
            await server.WaitPost(() =>
            {
                var mapSys = entMan.System<Robust.Server.GameObjects.MapSystem>();
                var mobStateSys = entMan.System<MobStateSystem>();

                mapSys.CreateMap(out var mapId);
                mimic = entMan.SpawnEntity("FishMobMimicFish", new MapCoordinates(0, 0, mapId));
                human = entMan.SpawnEntity("MobHuman", new MapCoordinates(1, 0, mapId));

                var mimicComp = entMan.GetComponent<MimicComponent>(mimic);
                unarmedHitConsumedBefore = mimicComp.PounceHitConsumed;

                // Случайный бросок не должен наносить урон/оглушение прыжка
                var thrownComp = entMan.EnsureComponent<ThrownItemComponent>(mimic);
                var hitEv = new ThrowDoHitEvent(mimic, human, thrownComp);
                entMan.EventBus.RaiseLocalEvent(mimic, ref hitEv);
                isParalyzedAfterUnarmedThrow = entMan.HasComponent<StunnedComponent>(human);

                // После окончания прыжка (StopThrowEvent) флаг снова закрывается
                mimicComp.PounceHitConsumed = false;
                var stopEv = new StopThrowEvent(mimic);
                entMan.EventBus.RaiseLocalEvent(mimic, ref stopEv);
                hitConsumedAfterStopThrow = mimicComp.PounceHitConsumed;

                // В недееспособном состоянии спящий мимик не перехватывает взаимодействие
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
                    Assert.That(incapacitatedInteract.Handled, Is.False);
                });
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }

    [Test]
    public async Task Mimic_RangedDamageWakesAmbush_AndDevourRequiresDeadTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();

        bool dormantAfterRangedHit = true;
        bool activeNpcAfterRangedHit = false;
        bool hasDoAfterOnCrit = true;
        bool hasDoAfterOnDead = false;

        try
        {
            await server.WaitPost(() =>
            {
                var mapSys = entMan.System<Robust.Server.GameObjects.MapSystem>();
                var damageable = entMan.System<DamageableSystem>();
                var mobStateSys = entMan.System<MobStateSystem>();

                mapSys.CreateMap(out var mapId);
                var mimic = entMan.SpawnEntity("FishMobMimicFish", new MapCoordinates(0, 0, mapId));
                var shooter = entMan.SpawnEntity("MobHuman", new MapCoordinates(3, 0, mapId));

                // Урон извне (например, от выстрела) должен пробуждать спящего мимика
                var dmg = new DamageSpecifier { DamageDict = { ["Piercing"] = 5 } };
                damageable.TryChangeDamage(mimic, dmg, origin: shooter);
                dormantAfterRangedHit = entMan.GetComponent<MimicComponent>(mimic).IsDormant;
                activeNpcAfterRangedHit = entMan.HasComponent<ActiveNPCComponent>(mimic);

                // Пожирание не должно запускаться на цели в Critical, но должно работать на Dead
                var victim = entMan.SpawnEntity("MobHuman", new MapCoordinates(0.5f, 0, mapId));
                mobStateSys.ChangeMobState(victim, MobState.Critical);
                var devourCritEv = new DevourActionEvent { Performer = mimic, Target = victim };
                entMan.EventBus.RaiseLocalEvent(mimic, devourCritEv);
                hasDoAfterOnCrit = entMan.TryGetComponent<DoAfterComponent>(mimic, out var doAfterComp) && doAfterComp.DoAfters.Count > 0;

                mobStateSys.ChangeMobState(victim, MobState.Dead);
                var devourDeadEv = new DevourActionEvent { Performer = mimic, Target = victim };
                entMan.EventBus.RaiseLocalEvent(mimic, devourDeadEv);
                hasDoAfterOnDead = entMan.TryGetComponent<DoAfterComponent>(mimic, out doAfterComp) && doAfterComp.DoAfters.Count > 0;
            });

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(dormantAfterRangedHit, Is.False);
                    Assert.That(activeNpcAfterRangedHit, Is.True);
                    Assert.That(hasDoAfterOnCrit, Is.False);
                    Assert.That(hasDoAfterOnDead, Is.True);
                });
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }
}
