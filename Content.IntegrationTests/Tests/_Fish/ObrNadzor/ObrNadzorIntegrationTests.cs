using System.Linq;
using Content.Server._Fish.ObrNadzor;
using Content.Server.Access.Systems;
using Content.Server.Power.Components;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.AlwaysPoweredMap;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.AlertLevel;
using Content.Shared.Electrocution;
using Content.Shared.Interaction.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Overlays;
using Content.Shared.Pinpointer;
using Content.Shared.Power;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.ObrNadzor;

[TestFixture]
[TestOf(typeof(ObrNadzorConsoleComponent))]
public sealed class ObrNadzorIntegrationTests
{
    private static readonly EntProtoId ConsoleId = "FishComputerObrNadzor";
    private static readonly EntProtoId EyeId = "FishObrNadzorConsoleEye";
    private static readonly EntProtoId ReleaseActionId = "FishActionObrNadzorRelease";
    private static readonly ProtoId<AlertLevelPrototype> NadzorLevelId = "FishNadzor";
    private static readonly ProtoId<RadioChannelPrototype> SecurityChannelId = "Security";
    private static readonly ProtoId<RadioChannelPrototype> CommonChannelId = "Common";
    private static readonly ProtoId<RadioChannelPrototype> SyndicateChannelId = "Syndicate";
    private static readonly ProtoId<AccessLevelPrototype> CentralCommandAccess = "CentralCommand";

    [Test]
    public async Task ConsolePrototypeSpawnsWithComponent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;
        var entMan = server.EntMan;
        var console = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            Assert.That(proto.HasIndex(ConsoleId));
            Assert.That(proto.HasIndex(EyeId));
            Assert.That(proto.HasIndex(ReleaseActionId));
            Assert.That(proto.HasIndex(NadzorLevelId));
        });

        await server.WaitPost(() =>
        {
            console = entMan.Spawn(ConsoleId);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ObrNadzorConsoleComponent>(console));

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.BlackoutDuration, Is.EqualTo(TimeSpan.FromSeconds(15)));
            Assert.That(comp.OversightDelay, Is.EqualTo(TimeSpan.FromSeconds(5)));
            Assert.That(comp.OversightAlertLevel, Is.EqualTo(NadzorLevelId));
            Assert.That(comp.RemoteEntityProto, Is.EqualTo(EyeId));
        });

        await server.WaitPost(() => entMan.DeleteEntity(console));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DestroyingConsoleClearsEyeSession()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var actionsSys = server.System<SharedActionsSystem>();
        var nadzor = server.System<ObrNadzorSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMap = await pair.CreateTestMap();
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var eye = EntityUid.Invalid;
        var releaseAction = EntityUid.Invalid;
        var selectResult = false;
        var takeoverResult = false;

        await server.WaitPost(() =>
        {
            stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            entMan.EnsureComponent<NavMapComponent>(stationMap.Grid.Owner);
            var coords = stationMap.GridCoords;

            var beacon = entMan.SpawnEntity(null, coords);
            entMan.EnsureComponent<NavMapBeaconComponent>(beacon);

            console = entMan.SpawnEntity(ConsoleId, coords);
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.BlackoutDuration = TimeSpan.Zero;

            actor = entMan.SpawnEntity("MobHuman", coords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);

            selectResult = nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon));
            takeoverResult = nadzor.TryStartTakeover((console, comp), actor);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(selectResult, Is.True);
            Assert.That(takeoverResult, Is.True);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.RemoteEntity, Is.Not.Null);
            Assert.That(entMan.TryGetEntity(comp.RemoteEntity, out var resolvedEye), Is.True);
            Assert.That(resolvedEye, Is.Not.Null);
            eye = resolvedEye!.Value;

            Assert.That(entMan.HasComponent<RelayInputMoverComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<StationAiOverlayComponent>(actor), Is.True);
            Assert.That(entMan.TryGetComponent<ObrNadzorSessionComponent>(actor, out var session), Is.True);
            Assert.That(session!.ReleaseAction, Is.Not.Null);
            releaseAction = session.ReleaseAction!.Value;

            Assert.That(actionsSys.GetActions(actor).Any(x => x.Owner == releaseAction), Is.True);
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(console);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(console), Is.True);
            Assert.That(entMan.Deleted(eye), Is.True);
            Assert.That(entMan.Deleted(actor), Is.False);
            Assert.That(entMan.HasComponent<RelayInputMoverComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<StationAiOverlayComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorSessionComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
            Assert.That(actionsSys.GetActions(actor).Any(x => x.Owner == releaseAction), Is.False);
        });

        await server.WaitPost(() => entMan.DeleteEntity(actor));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TakeoverWithoutNadzorTriggersBlackoutThenActivatesNadzorAndAiCapabilities()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var nadzor = server.System<ObrNadzorSystem>();
        var alertLevel = server.System<AlertLevelSystem>();
        var accessReader = server.System<AccessReaderSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMap = await pair.CreateTestMap();
        var consoleMap = await pair.CreateTestMap();
        var foreignMap = await pair.CreateTestMap();

        var station = EntityUid.Invalid;
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var beacon = EntityUid.Invalid;
        var apc = EntityUid.Invalid;
        var lockedDoor = EntityUid.Invalid;
        var foreignSource = EntityUid.Invalid;

        var selectResult = false;
        var takeoverResult = false;
        var stationAttemptCancelled = true;
        var foreignAttemptCancelled = false;
        var releaseResult = false;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            entMan.EnsureComponent<NavMapComponent>(stationMap.Grid.Owner);

            var stationCoords = stationMap.GridCoords;
            beacon = entMan.SpawnEntity(null, stationCoords);
            entMan.EnsureComponent<NavMapBeaconComponent>(beacon);

            apc = entMan.SpawnEntity("APCBasic", stationCoords);
            lockedDoor = entMan.SpawnEntity("AirlockCommandLocked", stationCoords);
            foreignSource = entMan.SpawnEntity(null, foreignMap.GridCoords);

            var consoleCoords = consoleMap.GridCoords;
            console = entMan.SpawnEntity(ConsoleId, consoleCoords);
            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            consoleComp.BlackoutDuration = TimeSpan.FromSeconds(0.35);
            consoleComp.OversightDelay = TimeSpan.FromSeconds(0.25);

            actor = entMan.SpawnEntity("MobHuman", consoleCoords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);

            var beaconNet = entMan.GetNetEntity(beacon);
            selectResult = nadzor.TrySelectBeacon((console, consoleComp), actor, beaconNet);
            takeoverResult = nadzor.TryStartTakeover((console, consoleComp), actor);
        });

        await pair.RunTicksSync(3);

        await server.WaitPost(() =>
        {
            // Проверка фильтрации карты для перехваченного канала (пропускаем карту глаза, отсекаем чужую карту).
            var secProto = server.ProtoMan.Index(SecurityChannelId);
            var stationAttempt = new RadioReceiveAttemptEvent(secProto, beacon, actor);
            entMan.EventBus.RaiseLocalEvent(actor, ref stationAttempt, broadcast: true);
            stationAttemptCancelled = stationAttempt.Cancelled;

            var foreignAttempt = new RadioReceiveAttemptEvent(secProto, foreignSource, actor);
            entMan.EventBus.RaiseLocalEvent(actor, ref foreignAttempt, broadcast: true);
            foreignAttemptCancelled = foreignAttempt.Cancelled;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(selectResult, Is.True);
            Assert.That(takeoverResult, Is.True);

            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(consoleComp.RemoteEntity, Is.Not.Null);
            // При старте блэкаута свет отключён, но код Надзор вводится только по окончании блэкаута.
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.False);
            Assert.That(alertLevel.IsLevelActive(station, "FishNadzor"), Is.False);
            Assert.That(alertLevel.IsLevelActive(station, "Sierra"), Is.False);

            // Возможности глаза ИИ + прослушивание станционных каналов ИИ без передатчика ИИ.
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<StationAiHeldComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<IgnoreUIRangeComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<ShowElectrocutionHUDComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<ShowJobIconsComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<ShowCrewIconsComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<ShowSatiationIconsComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<ShowHealthIconsComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<ShowHealthBarsComponent>(actor), Is.True);
            Assert.That(entMan.GetComponent<StationAiOverlayComponent>(actor).AllowCrossGrid, Is.True);

            Assert.That(entMan.HasComponent<IntrinsicRadioReceiverComponent>(actor), Is.True);
            Assert.That(entMan.HasComponent<IntrinsicRadioTransmitterComponent>(actor), Is.False);
            var radio = entMan.GetComponent<ActiveRadioComponent>(actor);
            Assert.That(radio.ReceiveAllChannels, Is.False);
            Assert.That(radio.GlobalReceive, Is.True);
            Assert.That(radio.Channels.Contains(SecurityChannelId), Is.True);
            Assert.That(radio.Channels.Contains(CommonChannelId), Is.True);
            Assert.That(radio.Channels.Contains(SyndicateChannelId), Is.False);

            Assert.That(stationAttemptCancelled, Is.False);
            Assert.That(foreignAttemptCancelled, Is.True);

            var doorReader = entMan.GetComponent<AccessReaderComponent>(lockedDoor);
            Assert.That(accessReader.IsAllowed(actor, lockedDoor, doorReader), Is.True);
        });

        // После завершения блэкаута свет возвращён, но код Надзор ещё отсрочен на OversightDelay.
        await pair.RunSeconds(0.45f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, "FishNadzor"), Is.False);
            Assert.That(alertLevel.IsLevelActive(station, "Sierra"), Is.False);
        });

        // После истечения задержки после блэкаута — код Надзор активирован, а Sierra НЕ вводится.
        await pair.RunSeconds(0.35f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, "FishNadzor"), Is.True);
            Assert.That(alertLevel.IsLevelActive(station, "Sierra"), Is.False);
        });

        // Снятие контроля полностью очищает временные возможности и доступ.
        await server.WaitPost(() =>
        {
            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            releaseResult = nadzor.TryReleaseSession((console, consoleComp), actor);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(releaseResult, Is.True);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<StationAiHeldComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<IgnoreUIRangeComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<StationAiOverlayComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<ActiveRadioComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<IntrinsicRadioReceiverComponent>(actor), Is.False);

            var doorReader = entMan.GetComponent<AccessReaderComponent>(lockedDoor);
            Assert.That(accessReader.IsAllowed(actor, lockedDoor, doorReader), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TakeoverWhenNadzorActiveSkipsBlackoutAndOverlappingBlackoutExtends()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var nadzor = server.System<ObrNadzorSystem>();
        var alertLevel = server.System<AlertLevelSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMap = await pair.CreateTestMap();
        var consoleMap = await pair.CreateTestMap();
        var station = EntityUid.Invalid;
        var console1 = EntityUid.Invalid;
        var console2 = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var beacon = EntityUid.Invalid;
        var apc = EntityUid.Invalid;

        var setLevel1 = false;
        var select1 = false;
        var takeover1 = false;
        var release1 = false;
        var clearLevel = false;
        var select2 = false;
        var takeover2 = false;
        var release2 = false;
        var select3 = false;
        var takeover3 = false;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            entMan.EnsureComponent<NavMapComponent>(stationMap.Grid.Owner);
            var coords = stationMap.GridCoords;

            beacon = entMan.SpawnEntity(null, coords);
            entMan.EnsureComponent<NavMapBeaconComponent>(beacon);

            apc = entMan.SpawnEntity("APCBasic", coords);

            var consoleCoords = consoleMap.GridCoords;
            console1 = entMan.SpawnEntity(ConsoleId, consoleCoords);
            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            comp1.BlackoutDuration = TimeSpan.FromSeconds(0.5);
            comp1.OversightDelay = TimeSpan.FromSeconds(0.25);

            console2 = entMan.SpawnEntity(ConsoleId, consoleCoords);
            var comp2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);
            comp2.BlackoutDuration = TimeSpan.FromSeconds(0.5);
            comp2.OversightDelay = TimeSpan.FromSeconds(0.25);

            actor = entMan.SpawnEntity("MobHuman", consoleCoords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);

            // 1) При уже активном коде Надзор (FishNadzor) — блэкаут НЕ запускается.
            setLevel1 = alertLevel.TrySetAdditionalLevel(station, "FishNadzor", true, playSound: false, announce: false, force: true);

            var beaconNet = entMan.GetNetEntity(beacon);
            select1 = nadzor.TrySelectBeacon((console1, comp1), actor, beaconNet);
            takeover1 = nadzor.TryStartTakeover((console1, comp1), actor);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(setLevel1, Is.True);
            Assert.That(select1, Is.True);
            Assert.That(takeover1, Is.True);
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.True);
        });

        await server.WaitPost(() =>
        {
            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            release1 = nadzor.TryReleaseSession((console1, comp1), actor);
        });

        await pair.RunTicksSync(1);

        await server.WaitPost(() =>
        {
            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);

            // Снимаем FishNadzor и проверяем пересекающиеся блэкауты от двух консолей.
            clearLevel = alertLevel.TrySetAdditionalLevel(station, "FishNadzor", false, playSound: false, announce: false, force: true);

            var beaconNet = entMan.GetNetEntity(beacon);
            select2 = nadzor.TrySelectBeacon((console1, comp1), actor, beaconNet);
            takeover2 = nadzor.TryStartTakeover((console1, comp1), actor);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(release1, Is.True);
            Assert.That(clearLevel, Is.True);
            Assert.That(select2, Is.True);
            Assert.That(takeover2, Is.True);
        });

        // Прошла половина первого блэкаута (0.3s из 0.5s), снимаем FishNadzor (ещё не активен) и запускаем второй блэкаут на 0.5s.
        await pair.RunSeconds(0.3f);

        await server.WaitPost(() =>
        {
            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            release2 = nadzor.TryReleaseSession((console1, comp1), actor);
        });

        await pair.RunTicksSync(1);

        await server.WaitPost(() =>
        {
            var comp2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);
            var beaconNet = entMan.GetNetEntity(beacon);
            select3 = nadzor.TrySelectBeacon((console2, comp2), actor, beaconNet);
            takeover3 = nadzor.TryStartTakeover((console2, comp2), actor);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(release2, Is.True);
            Assert.That(select3, Is.True);
            Assert.That(takeover3, Is.True);
        });

        // Ещё через 0.3s первый таймер (0.6s > 0.5s) уже бы истёк, но второй ещё активен -> свет выключен, Надзор ещё не введён.
        await pair.RunSeconds(0.3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.False);
            Assert.That(alertLevel.IsLevelActive(station, "FishNadzor"), Is.False);
        });

        // После истечения продлённого дедлайна — свет восстанавливается, но Надзор ждёт задержку после блэкаута.
        await pair.RunSeconds(0.35f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, "FishNadzor"), Is.False);
        });

        // После истечения задержки после блэкаута — вводится код Надзор.
        await pair.RunSeconds(0.35f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, "FishNadzor"), Is.True);
            Assert.That(alertLevel.IsLevelActive(station, "Sierra"), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DisconnectPowerLossAndDeathCleanupConsoleState()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var playerMan = server.PlayerMan;
        var uiSys = server.System<UserInterfaceSystem>();
        var nadzor = server.System<ObrNadzorSystem>();
        var mobState = server.System<MobStateSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMap = await pair.CreateTestMap();
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var beacon = EntityUid.Invalid;

        var select1 = false;
        EntityUid? opener1 = null;
        var select2 = false;
        var takeover2 = false;
        var select3 = false;
        var takeover3 = false;
        var select4 = false;
        var takeover4 = false;
        var uiOpenedBeforeRelease = false;
        var eye4 = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            entMan.EnsureComponent<NavMapComponent>(stationMap.Grid.Owner);
            var coords = stationMap.GridCoords;

            beacon = entMan.SpawnEntity(null, coords);
            entMan.EnsureComponent<NavMapBeaconComponent>(beacon);

            // Обесточенную консоль сервер не даёт открыть.
            entMan.EnsureComponent<AlwaysPoweredMapComponent>(stationMap.MapUid);
            console = entMan.SpawnEntity(ConsoleId, coords);
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.BlackoutDuration = TimeSpan.Zero;

            actor = entMan.SpawnEntity("MobHuman", coords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor);

            var beaconNet = entMan.GetNetEntity(beacon);
            select1 = nadzor.TrySelectBeacon((console, comp), actor, beaconNet);
            opener1 = comp.Opener;

            // 1) Отключение игрока до takeover сбрасывает Opener.
            playerMan.SetAttachedEntity(session, null);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(select1, Is.True);
            Assert.That(opener1, Is.EqualTo(actor));

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.Opener, Is.Null);
            Assert.That(comp.TargetBeacon, Is.Null);
        });

        // 2) Потеря питания консоли завершает активную сессию.
        await server.WaitPost(() =>
        {
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor);

            select2 = nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon));
            takeover2 = nadzor.TryStartTakeover((console, comp), actor);

            var powerEv = new PowerChangedEvent(false, 0);
            entMan.EventBus.RaiseLocalEvent(console, ref powerEv);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(select2, Is.True);
            Assert.That(takeover2, Is.True);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.RemoteEntity, Is.Null);
            Assert.That(comp.OperatorBody, Is.Null);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
        });

        // 3) Смерть оператора завершает активную сессию.
        await server.WaitPost(() =>
        {
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            select3 = nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon));
            takeover3 = nadzor.TryStartTakeover((console, comp), actor);

            mobState.ChangeMobState(actor, MobState.Dead);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(select3, Is.True);
            Assert.That(takeover3, Is.True);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.RemoteEntity, Is.Null);
            Assert.That(comp.OperatorBody, Is.Null);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
        });

        // 4) Нажатие кнопки «Снять контроль» в консоли закрывает UI консоли и выкидывает из глаза на станции.
        await server.WaitPost(() =>
        {
            mobState.ChangeMobState(actor, MobState.Alive);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.OversightDelay = TimeSpan.Zero;
            uiSys.OpenUi(console, ObrNadzorUiKey.Key, actor);
            select4 = nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon));
            takeover4 = nadzor.TryStartTakeover((console, comp), actor);
            uiOpenedBeforeRelease = uiSys.IsUiOpen(console, ObrNadzorUiKey.Key, actor);
            if (comp.RemoteEntity != null && entMan.TryGetEntity(comp.RemoteEntity, out var resolvedEye))
                eye4 = resolvedEye.Value;

            uiSys.RaiseUiMessage(console, ObrNadzorUiKey.Key, new ObrNadzorReleaseSessionBuiMsg { Actor = actor });
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(select4, Is.True);
            Assert.That(takeover4, Is.True);
            Assert.That(uiOpenedBeforeRelease, Is.True);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(uiSys.IsUiOpen(console, ObrNadzorUiKey.Key, actor), Is.False);
            Assert.That(uiSys.IsUiOpen(console, ObrNadzorUiKey.Key), Is.False);
            Assert.That(comp.RemoteEntity, Is.Null);
            Assert.That(comp.OperatorBody, Is.Null);
            Assert.That(entMan.Deleted(eye4), Is.True);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorSessionComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<StationAiOverlayComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<RelayInputMoverComponent>(actor), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TakeoverGuardsTripFlagAndActionRelease()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var xformSys = server.System<SharedTransformSystem>();
        var nadzor = server.System<ObrNadzorSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMapA = await pair.CreateTestMap();
        var stationMapB = await pair.CreateTestMap();

        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var beacon = EntityUid.Invalid;
        var apc = EntityUid.Invalid;
        var staleEye = EntityUid.Invalid;

        var selectInitial = false;
        var takeoverWithoutAccess = false;
        var selectAfterRegrant = false;
        var takeoverStationChanged = false;
        var selectValid = false;
        var takeoverValid = false;
        var actionReleaseHandled = false;

        await server.WaitPost(() =>
        {
            stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMapA.Grid.Owner]);
            stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMapB.Grid.Owner]);

            entMan.EnsureComponent<NavMapComponent>(stationMapA.Grid.Owner);
            entMan.EnsureComponent<NavMapComponent>(stationMapB.Grid.Owner);

            beacon = entMan.SpawnEntity(null, stationMapA.GridCoords);
            entMan.EnsureComponent<NavMapBeaconComponent>(beacon);
            apc = entMan.SpawnEntity("APCBasic", stationMapA.GridCoords);

            console = entMan.SpawnEntity(ConsoleId, stationMapA.GridCoords);
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.BlackoutDuration = TimeSpan.FromSeconds(0.35);
            comp.OversightDelay = TimeSpan.Zero;

            actor = entMan.SpawnEntity("MobHuman", stationMapA.GridCoords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);

            // 1) Потеря доступа ЦК после выбора маяка блокирует захват.
            selectInitial = nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon));
            RevokeCentralCommandAccess(entMan, accessSystem, actor);
            takeoverWithoutAccess = nadzor.TryStartTakeover((console, comp), actor);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(selectInitial, Is.True);
            Assert.That(takeoverWithoutAccess, Is.False);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.RemoteEntity, Is.Null);
            Assert.That(entMan.HasComponent<ObrNadzorSessionComponent>(actor), Is.False);
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
        });

        await server.WaitPost(() =>
        {
            // 2) Перенос маяка на другую станцию сбрасывает выбор и блокирует захват.
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            GrantCentralCommandAccess(entMan, accessSystem, actor);
            selectAfterRegrant = nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon));
            xformSys.SetCoordinates(beacon, stationMapB.GridCoords);
            takeoverStationChanged = nadzor.TryStartTakeover((console, comp), actor);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(selectAfterRegrant, Is.True);
            Assert.That(takeoverStationChanged, Is.False);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.Opener, Is.Null);
            Assert.That(comp.TargetBeacon, Is.Null);
            Assert.That(comp.TargetStation, Is.Null);
            Assert.That(comp.RemoteEntity, Is.Null);
        });

        await server.WaitPost(() =>
        {
            // 3) Возврат маяка на станцию A: блэкаут + перегрузка APC (TripFlag) + сторонний глаз не ломает сессию.
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            xformSys.SetCoordinates(beacon, stationMapA.GridCoords);
            selectValid = nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon));
            takeoverValid = nadzor.TryStartTakeover((console, comp), actor);

            var apcComp = entMan.GetComponent<ApcComponent>(apc);
            apcComp.TripFlag = true;

            staleEye = entMan.SpawnEntity(EyeId, stationMapA.GridCoords);
            var staleMarker = entMan.EnsureComponent<ObrNadzorEyeComponent>(staleEye);
            staleMarker.Console = console;
            entMan.DeleteEntity(staleEye);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(selectValid, Is.True);
            Assert.That(takeoverValid, Is.True);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.RemoteEntity, Is.Not.Null);
            Assert.That(entMan.HasComponent<ObrNadzorSessionComponent>(actor), Is.True);
        });

        // После окончания блэкаута APC с TripFlag остаётся отключённым и сохраняет TripFlag.
        await pair.RunSeconds(0.45f);

        await server.WaitAssertion(() =>
        {
            var apcComp = entMan.GetComponent<ApcComponent>(apc);
            Assert.That(apcComp.MainBreakerEnabled, Is.False);
            Assert.That(apcComp.TripFlag, Is.True);
        });

        // Снятие контроля через событие действия ObrNadzorReleaseSessionEvent.
        await server.WaitPost(() =>
        {
            var ev = new ObrNadzorReleaseSessionEvent { Performer = actor };
            entMan.EventBus.RaiseLocalEvent(actor, ev, broadcast: true);
            actionReleaseHandled = ev.Handled;
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(actionReleaseHandled, Is.True);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.RemoteEntity, Is.Null);
            Assert.That(comp.OperatorBody, Is.Null);
            Assert.That(entMan.HasComponent<ObrNadzorSessionComponent>(actor), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static void GrantCentralCommandAccess(IEntityManager entMan, AccessSystem accessSystem, EntityUid actor)
    {
        var access = entMan.EnsureComponent<AccessComponent>(actor);
        accessSystem.TrySetTags(actor, [CentralCommandAccess], access);
    }

    private static void RevokeCentralCommandAccess(IEntityManager entMan, AccessSystem accessSystem, EntityUid actor)
    {
        if (!entMan.TryGetComponent<AccessComponent>(actor, out var access))
            return;

        accessSystem.TrySetTags(actor, Array.Empty<ProtoId<AccessLevelPrototype>>(), access);
    }
}
