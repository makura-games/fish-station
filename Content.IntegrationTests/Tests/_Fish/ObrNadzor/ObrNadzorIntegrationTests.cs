using System.Collections.Generic;
using System.Linq;
using Content.Client._Fish.ObrNadzor;
using Content.Server._Fish.ObrNadzor;
using Content.Server.Access.Systems;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.Medical.CrewMonitoring;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Server.SurveillanceCamera;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.AlertLevel;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.DeviceNetwork.Events;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Station;
using Content.Shared.SurveillanceCamera;
using Content.Shared.SurveillanceCamera.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Server.GameObjects;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.ObrNadzor;

[TestFixture]
[TestOf(typeof(ObrNadzorConsoleComponent))]
public sealed class ObrNadzorIntegrationTests
{
    private static readonly EntProtoId ConsoleId = "FishComputerObrNadzor";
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
        });

        await server.WaitPost(() => entMan.DeleteEntity(console));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DestroyingConsoleClearsSession()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var actionsSys = server.System<SharedActionsSystem>();
        var nadzor = server.System<ObrNadzorSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMap = await pair.CreateTestMap();
        var station = EntityUid.Invalid;
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var releaseAction = EntityUid.Invalid;
        var takeoverResult = false;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            var coords = stationMap.GridCoords;
            console = entMan.SpawnEntity(ConsoleId, coords);
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.BlackoutDuration = TimeSpan.Zero;
            comp.OversightDelay = TimeSpan.Zero;

            actor = entMan.SpawnEntity("MobHuman", coords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);

            takeoverResult = nadzor.TryStartTakeover((console, comp), actor, station.Id);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(takeoverResult, Is.True);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.SessionActive, Is.True);
            Assert.That(comp.TargetStation, Is.EqualTo(station));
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
            Assert.That(entMan.Deleted(actor), Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorSessionComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
            Assert.That(actionsSys.GetActions(actor).Any(x => x.Owner == releaseAction), Is.False);
        });

        await server.WaitPost(() => entMan.DeleteEntity(actor));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TakeoverActivatesDelayedNadzorCamerasCrewRadioAndReleaseLiftsNadzor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var playerMan = server.PlayerMan;
        var uiSys = server.System<UserInterfaceSystem>();
        var nadzor = server.System<ObrNadzorSystem>();
        var alertLevel = server.System<AlertLevelSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();
        var camSys = server.System<SurveillanceCameraSystem>();
        var powerSys = server.System<PowerReceiverSystem>();
        var singletonServer = server.System<SingletonDeviceNetServerSystem>();
        var client = pair.Client;

        await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, true));

        var stationMap = await pair.CreateTestMap();
        var consoleMap = await pair.CreateTestMap();
        var foreignMap = await pair.CreateTestMap();

        var station = EntityUid.Invalid;
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var apc = EntityUid.Invalid;
        var camera = EntityUid.Invalid;
        var offCameraProp = EntityUid.Invalid;
        var crewServer = EntityUid.Invalid;
        var foreignSource = EntityUid.Invalid;

        var cameraAddress = string.Empty;
        var takeoverResult = false;
        var switchCameraResult = false;
        var stationAttemptCancelled = true;
        var foreignAttemptCancelled = false;
        var uiOpenedBeforeRelease = false;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            var stationCoords = stationMap.GridCoords;
            entMan.SpawnEntity("CableApcExtension", stationCoords);
            apc = entMan.SpawnEntity("APCBasic", stationCoords);
            foreignSource = entMan.SpawnEntity(null, foreignMap.GridCoords);

            camera = entMan.SpawnEntity("SurveillanceCameraGeneral", stationCoords);
            powerSys.SetNeedsPower(camera, false);
            var camComp = entMan.GetComponent<SurveillanceCameraComponent>(camera);
            camSys.SetActive(camera, true, camComp);

            // Сущность далеко вне зоны обзора камеры проверяет отсутствие рекурсивного PVS-override на сетке станции.
            offCameraProp = entMan.SpawnEntity("ToolboxElectrical", new EntityCoordinates(stationMap.Grid.Owner, 100, 100));

            crewServer = entMan.SpawnEntity("CrewMonitoringServer", stationCoords);
            powerSys.SetNeedsPower(crewServer, false);
            var consoleCoords = consoleMap.GridCoords;
            console = entMan.SpawnEntity(ConsoleId, consoleCoords);
            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            consoleComp.BlackoutDuration = TimeSpan.FromSeconds(0.35);
            consoleComp.OversightDelay = TimeSpan.FromSeconds(0.25);

            actor = entMan.SpawnEntity("MobHuman", consoleCoords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor);
        });

        await pair.RunTicksSync(3);

        await server.WaitPost(() =>
        {
            var stationCoords = stationMap.GridCoords;
            singletonServer.TryGetActiveServerAddress<CrewMonitoringServerComponent>(station, out _);
            var crewServerDevNet = entMan.GetComponent<DeviceNetworkComponent>(crewServer);
            var sensorPacket = new DeviceNetworkPacketEvent<SuitSensorStatusPayload>(
                0,
                crewServerDevNet.Address,
                0,
                "sensor-1",
                (crewServer, crewServerDevNet),
                new SuitSensorStatusPayload
                {
                    Data = new SuitSensorStatus(
                        entMan.GetNetEntity(crewServer),
                        entMan.GetNetEntity(crewServer),
                        "Test Crew",
                        "Engineer",
                        "JobIconStationEngineer",
                        ["Engineering"],
                        stationMap.MapId)
                    {
                        IsAlive = true,
                        Coordinates = entMan.GetNetCoordinates(stationCoords),
                    },
                });
            entMan.EventBus.RaiseLocalEvent(crewServer, ref sensorPacket);

            cameraAddress = entMan.GetComponent<DeviceNetworkComponent>(camera).Address;
            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            uiSys.OpenUi(console, ObrNadzorUiKey.Key, actor);
            takeoverResult = nadzor.TryStartTakeover((console, consoleComp), actor, station.Id);
            switchCameraResult = nadzor.TrySwitchCamera((console, consoleComp), actor, cameraAddress);
            uiOpenedBeforeRelease = uiSys.IsUiOpen(console, ObrNadzorUiKey.Key, actor);
        });

        await pair.RunTicksSync(3);

        await server.WaitPost(() =>
        {
            var secProto = server.ProtoMan.Index(SecurityChannelId);
            var stationAttempt = new RadioReceiveAttemptEvent(secProto, camera, actor);
            entMan.EventBus.RaiseLocalEvent(actor, ref stationAttempt, broadcast: true);
            stationAttemptCancelled = stationAttempt.Cancelled;

            var foreignAttempt = new RadioReceiveAttemptEvent(secProto, foreignSource, actor);
            entMan.EventBus.RaiseLocalEvent(actor, ref foreignAttempt, broadcast: true);
            foreignAttemptCancelled = foreignAttempt.Cancelled;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(takeoverResult, Is.True);
            Assert.That(switchCameraResult, Is.True);
            Assert.That(uiOpenedBeforeRelease, Is.True);

            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(consoleComp.SessionActive, Is.True);
            Assert.That(consoleComp.ActiveCamera, Is.EqualTo(camera));
            Assert.That(consoleComp.ActiveCameraAddress, Is.EqualTo(cameraAddress));

            // При старте блэкаута свет отключён, но код Надзор вводится только после задержки по окончании блэкаута.
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.False);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.False);

            // Перехват станционных радиоканалов без передатчика ИИ.
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.True);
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

            // BUI-состояние содержит камеры и мониторинг экипажа целевой станции.
            Assert.That(uiSys.TryGetUiState<ObrNadzorBuiState>(console, ObrNadzorUiKey.Key, out var state), Is.True);
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.SessionActive, Is.True);
            Assert.That(state.TargetStationId, Is.EqualTo(station.Id));
            Assert.That(state.ActiveCamera, Is.EqualTo(entMan.GetNetEntity(camera)));
            Assert.That(state.Cameras.ContainsKey(cameraAddress), Is.True);
            Assert.That(singletonServer.IsActiveServer(crewServer), Is.True);
            Assert.That(state.HasCrewServer, Is.True);
            Assert.That(state.CrewSensors.Any(s => s.Name == "Test Crew"), Is.True);
        });

        await client.WaitAssertion(() =>
        {
            var gridNet = entMan.GetNetEntity(stationMap.Grid.Owner);
            var offCameraNet = entMan.GetNetEntity(offCameraProp);
            Assert.That(client.EntMan.TryGetEntity(gridNet, out _), Is.True);
            Assert.That(client.EntMan.TryGetEntity(offCameraNet, out _), Is.False);
        });

        // После завершения блэкаута свет возвращён, но код Надзор ещё отсрочен на OversightDelay.
        await pair.RunSeconds(0.45f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.False);
        });

        // После истечения задержки после блэкаута — код Надзор активирован.
        await pair.RunSeconds(0.35f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.True);
        });

        // Нажатие «Снять контроль» автоматически снимает код Надзора, закрывает менюшки и очищает сессию.
        await server.WaitPost(() =>
        {
            uiSys.RaiseUiMessage(console, ObrNadzorUiKey.Key, new ObrNadzorReleaseSessionBuiMsg { Actor = actor });
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(consoleComp.SessionActive, Is.False);
            Assert.That(consoleComp.ActiveCamera, Is.Null);
            Assert.That(consoleComp.OperatorBody, Is.Null);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.False);
            Assert.That(uiSys.IsUiOpen(console, ObrNadzorUiKey.Key, actor), Is.False);
            Assert.That(uiSys.IsUiOpen(console, ObrNadzorUiKey.Key), Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorSessionComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<ActiveRadioComponent>(actor), Is.False);
            Assert.That(entMan.HasComponent<IntrinsicRadioReceiverComponent>(actor), Is.False);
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
        var apc = EntityUid.Invalid;

        var setLevel1 = false;
        var takeover1 = false;
        var release1 = false;
        var takeover2 = false;
        var takeover3 = false;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            apc = entMan.SpawnEntity("APCBasic", stationMap.GridCoords);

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
            setLevel1 = alertLevel.TrySetAdditionalLevel(station, NadzorLevelId, true, playSound: false, announce: false, force: true);
            takeover1 = nadzor.TryStartTakeover((console1, comp1), actor, station.Id);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(setLevel1, Is.True);
            Assert.That(takeover1, Is.True);
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.True);
        });

        // Снятие контроля на console1 автоматически снимает FishNadzor.
        await server.WaitPost(() =>
        {
            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            release1 = nadzor.TryReleaseSession((console1, comp1), actor);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(release1, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.False);
        });

        // 2) Пересекающиеся блэкауты с двух консолей от двух операторов продлевают таймер.
        var actor2 = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            actor2 = entMan.SpawnEntity("MobHuman", consoleMap.GridCoords);
            GrantCentralCommandAccess(entMan, accessSystem, actor2);

            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            takeover2 = nadzor.TryStartTakeover((console1, comp1), actor, station.Id);
        });

        await pair.RunSeconds(0.3f);

        await server.WaitPost(() =>
        {
            var comp2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);
            takeover3 = nadzor.TryStartTakeover((console2, comp2), actor2, station.Id);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(takeover2, Is.True);
            Assert.That(takeover3, Is.True);
        });

        // Ещё через 0.3s первый таймер (0.6s > 0.5s) уже бы истёк, но второй ещё активен -> свет выключен, Надзор ещё не введён.
        await pair.RunSeconds(0.3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.False);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.False);
        });

        // После истечения продлённого дедлайна — свет восстанавливается, но Надзор ждёт задержку после блэкаута.
        await pair.RunSeconds(0.35f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.False);
        });

        // После истечения задержки после блэкаута — вводится код Надзор.
        await pair.RunSeconds(0.35f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PowerLossDeathTripFlagAndActionReleaseWork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var playerMan = server.PlayerMan;
        var nadzor = server.System<ObrNadzorSystem>();
        var alertLevel = server.System<AlertLevelSystem>();
        var mobState = server.System<MobStateSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMap = await pair.CreateTestMap();
        var consoleMap = await pair.CreateTestMap();
        var station = EntityUid.Invalid;
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var apc = EntityUid.Invalid;

        var takeoverWithoutAccess = false;
        var takeover1 = false;
        var takeover2 = false;
        var takeover3 = false;
        var actionReleaseHandled = false;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            apc = entMan.SpawnEntity("APCBasic", stationMap.GridCoords);
            var consoleCoords = consoleMap.GridCoords;
            console = entMan.SpawnEntity(ConsoleId, consoleCoords);
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.BlackoutDuration = TimeSpan.Zero;
            comp.OversightDelay = TimeSpan.Zero;

            actor = entMan.SpawnEntity("MobHuman", consoleCoords);
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor);

            // 1) Без доступа ЦК захват блокируется.
            takeoverWithoutAccess = nadzor.TryStartTakeover((console, comp), actor, station.Id);

            // 2) Потеря питания консоли завершает сессию.
            GrantCentralCommandAccess(entMan, accessSystem, actor);
            takeover1 = nadzor.TryStartTakeover((console, comp), actor, station.Id);

            var powerEv = new PowerChangedEvent(false, 0);
            entMan.EventBus.RaiseLocalEvent(console, ref powerEv);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(takeoverWithoutAccess, Is.False);
            Assert.That(takeover1, Is.True);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.SessionActive, Is.False);
            Assert.That(comp.OperatorBody, Is.Null);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
        });

        // 3) Смерть оператора завершает сессию.
        await server.WaitPost(() =>
        {
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            takeover2 = nadzor.TryStartTakeover((console, comp), actor, station.Id);
            mobState.ChangeMobState(actor, MobState.Dead);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(takeover2, Is.True);
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.SessionActive, Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
        });

        // 4) TripFlag сохраняется после блэкаута, а действие ObrNadzorReleaseSessionEvent снимает контроль и код Надзора.
        await server.WaitPost(() =>
        {
            mobState.ChangeMobState(actor, MobState.Alive);
            alertLevel.TrySetAdditionalLevel(station, NadzorLevelId, false, playSound: false, announce: false, force: true);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.BlackoutDuration = TimeSpan.FromSeconds(0.35);
            comp.OversightDelay = TimeSpan.Zero;
            takeover3 = nadzor.TryStartTakeover((console, comp), actor, station.Id);

            entMan.GetComponent<ApcComponent>(apc).TripFlag = true;
        });

        await pair.RunSeconds(0.45f);

        await server.WaitAssertion(() =>
        {
            Assert.That(takeover3, Is.True);
            var apcComp = entMan.GetComponent<ApcComponent>(apc);
            Assert.That(apcComp.MainBreakerEnabled, Is.False);
            Assert.That(apcComp.TripFlag, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.True);
        });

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
            Assert.That(comp.SessionActive, Is.False);
            Assert.That(comp.OperatorBody, Is.Null);
            Assert.That(alertLevel.IsLevelActive(station, NadzorLevelId), Is.False);
            Assert.That(entMan.HasComponent<ObrNadzorSessionComponent>(actor), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConstructedCameraSubnetDisambiguationSharedViewersAndAccessRevocation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var uiSys = server.System<UserInterfaceSystem>();
        var nadzor = server.System<ObrNadzorSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();
        var camSys = server.System<SurveillanceCameraSystem>();
        var powerSys = server.System<PowerReceiverSystem>();
        var playerMan = server.ResolveDependency<Robust.Server.Player.IPlayerManager>();

        var stationMap = await pair.CreateTestMap();
        var consoleMap = await pair.CreateTestMap();
        var station = EntityUid.Invalid;
        var console1 = EntityUid.Invalid;
        var console2 = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var actor2 = EntityUid.Invalid;
        var camGeneral = EntityUid.Invalid;
        var camConstructedEng = EntityUid.Invalid;

        ProtoId<DeviceFrequencyPrototype> generalSubnet = "SurveillanceCameraGeneral";
        ProtoId<DeviceFrequencyPrototype> engSubnet = "SurveillanceCameraEngineering";
        ProtoId<DeviceFrequencyPrototype> secSubnet = "SurveillanceCameraSecurity";

        var wrongSubnetSwitchResult = true;
        var switchEngResult = false;
        var invalidSubnetResult = true;
        var refreshResult = false;
        var disconnectResult = false;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            var stationCoords = stationMap.GridCoords;
            entMan.SpawnEntity("CableApcExtension", stationCoords);
            camGeneral = entMan.SpawnEntity("SurveillanceCameraGeneral", stationCoords);
            powerSys.SetNeedsPower(camGeneral, false);
            camSys.SetActive(camGeneral, true, entMan.GetComponent<SurveillanceCameraComponent>(camGeneral));

            // Настраиваем построенную камеру через стандартный BUI (у неё ReceiveFrequency задаётся без ReceiveFrequencyId).
            camConstructedEng = entMan.SpawnEntity("SurveillanceCameraConstructed", stationCoords);
            powerSys.SetNeedsPower(camConstructedEng, false);
            var engCamComp = entMan.GetComponent<SurveillanceCameraComponent>(camConstructedEng);
            camSys.SetActive(camConstructedEng, true, engCamComp);

            console1 = entMan.SpawnEntity(ConsoleId, consoleMap.GridCoords);
            var c1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            c1.BlackoutDuration = TimeSpan.Zero;
            c1.OversightDelay = TimeSpan.FromSeconds(10);

            console2 = entMan.SpawnEntity(ConsoleId, consoleMap.GridCoords);
            var c2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);
            c2.BlackoutDuration = TimeSpan.Zero;
            c2.OversightDelay = TimeSpan.FromSeconds(10);

            actor = entMan.SpawnEntity("MobHuman", consoleMap.GridCoords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor);

            actor2 = entMan.SpawnEntity("MobHuman", consoleMap.GridCoords);
            GrantCentralCommandAccess(entMan, accessSystem, actor2);
        });

        await pair.RunTicksSync(3);

        await server.WaitPost(() =>
        {
            var c1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            var c2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);

            uiSys.OpenUi(camConstructedEng, SurveillanceCameraSetupUiKey.Camera, actor);
            uiSys.RaiseUiMessage(camConstructedEng, SurveillanceCameraSetupUiKey.Camera,
                new SurveillanceCameraSetupSetName("Constructed Eng") { Actor = actor, UiKey = SurveillanceCameraSetupUiKey.Camera });
            // SurveillanceCameraEngineering — первый элемент setupAvailableNetworks у SurveillanceCameraConstructed.
            uiSys.RaiseUiMessage(camConstructedEng, SurveillanceCameraSetupUiKey.Camera,
                new SurveillanceCameraSetupSetNetwork(0) { Actor = actor, UiKey = SurveillanceCameraSetupUiKey.Camera });
            var engDevNet = entMan.GetComponent<DeviceNetworkComponent>(camConstructedEng);
            Assert.That(engDevNet.ReceiveFrequencyId, Is.Null);
            Assert.That(engDevNet.ReceiveFrequency, Is.Not.Null);
            Assert.That(engDevNet.Address, Is.Not.Empty);
            var engAddress = engDevNet.Address;

            uiSys.OpenUi(console1, ObrNadzorUiKey.Key, actor);
            uiSys.OpenUi(console2, ObrNadzorUiKey.Key, actor);
            Assert.That(nadzor.TryStartTakeover((console1, c1), actor, station.Id), Is.True);
            Assert.That(nadzor.TryStartTakeover((console2, c2), actor2, station.Id), Is.True);

            // Явно переданная неверная подсеть не должна подхватывать камеру из другой подсети.
            wrongSubnetSwitchResult = nadzor.TrySwitchCamera((console1, c1), actor, engAddress, generalSubnet);
            switchEngResult = nadzor.TrySwitchCamera((console1, c1), actor, engAddress, engSubnet);
            Assert.That(nadzor.TrySwitchCamera((console2, c2), actor, engAddress, engSubnet), Is.True);

            // Попытка выбрать несуществующую подсеть не должна отключать текущую камеру.
            invalidSubnetResult = nadzor.TrySelectSubnet((console1, c1), actor, secSubnet);
            refreshResult = nadzor.TryRefreshUi((console1, c1), actor);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(wrongSubnetSwitchResult, Is.False);
            Assert.That(switchEngResult, Is.True);
            Assert.That(invalidSubnetResult, Is.False);
            Assert.That(refreshResult, Is.True);

            var c1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            Assert.That(c1.ActiveCamera, Is.EqualTo(camConstructedEng));

            Assert.That(uiSys.TryGetUiState<ObrNadzorBuiState>(console1, ObrNadzorUiKey.Key, out var state), Is.True);
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.Subnets.Contains(generalSubnet), Is.True);
            Assert.That(state.Subnets.Contains(engSubnet), Is.True);
            Assert.That(state.Cameras.ContainsValue("Constructed Eng"), Is.True);
            Assert.That(camSys.IsGettingViewed(camConstructedEng), Is.True);
            var session = playerMan.Sessions.First();
            Assert.That(session.ViewSubscriptions.Contains(camConstructedEng), Is.True);
        });

        // Закрытие первой консоли не снимает подписку просмотра камеры, пока открыта вторая консоль.
        await server.WaitPost(() =>
        {
            uiSys.CloseUi(console1, ObrNadzorUiKey.Key, actor);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(uiSys.IsUiOpen(console1, ObrNadzorUiKey.Key, actor), Is.False);
            Assert.That(uiSys.IsUiOpen(console2, ObrNadzorUiKey.Key, actor), Is.True);
            Assert.That(camSys.IsGettingViewed(camConstructedEng), Is.True);
            var session = playerMan.Sessions.First();
            Assert.That(session.ViewSubscriptions.Contains(camConstructedEng), Is.True);
        });

        // Отключение камеры на второй консоли полностью снимает подписку зрителя.
        await server.WaitPost(() =>
        {
            var c2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);
            disconnectResult = nadzor.TryDisconnectCamera((console2, c2), actor);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(disconnectResult, Is.True);
            Assert.That(camSys.IsGettingViewed(camConstructedEng), Is.False);
            var session = playerMan.Sessions.First();
            Assert.That(session.ViewSubscriptions.Contains(camConstructedEng), Is.False);
        });

        // Смена управляемого тела должна снимать PVS-подписку на камеру даже без ActorComponent на старом теле.
        await server.WaitPost(() =>
        {
            var engAddress = entMan.GetComponent<DeviceNetworkComponent>(camConstructedEng).Address;
            var c2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);
            Assert.That(nadzor.TrySwitchCamera((console2, c2), actor, engAddress, engSubnet), Is.True);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var session = playerMan.Sessions.First();
            Assert.That(session.ViewSubscriptions.Contains(camConstructedEng), Is.True);
        });

        await server.WaitPost(() =>
        {
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor2);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var session = playerMan.Sessions.First();
            Assert.That(session.ViewSubscriptions.Contains(camConstructedEng), Is.False);
        });

        // Возвращаем тело и проверяем, что отзыв доступа закрывает UI на ближайшем периодическом обновлении.
        await server.WaitPost(() =>
        {
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor);
            uiSys.OpenUi(console2, ObrNadzorUiKey.Key, actor);
            var access = entMan.GetComponent<AccessComponent>(actor);
            access.Tags.Remove(CentralCommandAccess);
            entMan.Dirty(actor, access);
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(uiSys.IsUiOpen(console2, ObrNadzorUiKey.Key, actor), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TakeoverButtonOpensConfirmDialogAndStartsTakeover()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var uiSys = server.System<UserInterfaceSystem>();
        var accessSystem = server.System<AccessSystem>();
        var stationSys = server.System<StationSystem>();
        var playerMan = server.ResolveDependency<Robust.Server.Player.IPlayerManager>();

        var stationMap = await pair.CreateTestMap();
        var consoleMap = await pair.CreateTestMap();
        var station = EntityUid.Invalid;
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            console = entMan.SpawnEntity(ConsoleId, consoleMap.GridCoords);
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.BlackoutDuration = TimeSpan.Zero;
            comp.OversightDelay = TimeSpan.FromSeconds(10);

            actor = entMan.SpawnEntity("MobHuman", consoleMap.GridCoords);
            GrantCentralCommandAccess(entMan, accessSystem, actor);
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor);

            uiSys.OpenUi(console, ObrNadzorUiKey.Key, actor);
        });

        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var uiMan = client.ResolveDependency<IUserInterfaceManager>();
            var window = uiMan.WindowRoot.Children.OfType<ObrNadzorWindow>().FirstOrDefault();
            Assert.That(window, Is.Not.Null);
            Assert.That(window!.TakeoverButton.Disabled, Is.False);

            // Нажимаем «Взять удалённый контроль» и проверяем открытие окна подтверждения.
            window.TakeoverButton.Pressed = true;
            window.TakeoverButton.Pressed = false;
            var pressMethod = typeof(BaseButton).GetMethod(
                "DoPressed",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (pressMethod != null)
            {
                pressMethod.Invoke(window.TakeoverButton, [null]);
            }
            else
            {
                var onPressedField = typeof(BaseButton).GetField(
                    "OnPressed",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var del = (Action<BaseButton.ButtonEventArgs>) onPressedField?.GetValue(window.TakeoverButton);
                del?.Invoke(new BaseButton.ButtonEventArgs(window.TakeoverButton, default));
            }

            var confirmTitle = Loc.GetString("obr-nadzor-confirm-title");
            var confirmWindow = uiMan.WindowRoot.Children
                .OfType<DefaultWindow>()
                .FirstOrDefault(w => w.Title == confirmTitle);
            Assert.That(confirmWindow, Is.Not.Null);
            Assert.That(confirmWindow!.IsOpen, Is.True);

            var confirmText = Loc.GetString("obr-nadzor-confirm-ok");
            var confirmButton = FindButtons(confirmWindow).FirstOrDefault(b => b.Text == confirmText);
            Assert.That(confirmButton, Is.Not.Null);

            var confirmOnPressedField = typeof(BaseButton).GetField(
                "OnPressed",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var confirmDel = (Action<BaseButton.ButtonEventArgs>) confirmOnPressedField?.GetValue(confirmButton);
            confirmDel?.Invoke(new BaseButton.ButtonEventArgs(confirmButton!, default));
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.SessionActive, Is.True);
            Assert.That(comp.TargetStation, Is.EqualTo(station));
        });

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Button> FindButtons(Control root)
    {
        foreach (var child in root.Children)
        {
            if (child is Button btn)
                yield return btn;

            foreach (var nested in FindButtons(child))
                yield return nested;
        }
    }

    private static void GrantCentralCommandAccess(IEntityManager entMan, AccessSystem accessSystem, EntityUid actor)
    {
        var access = entMan.EnsureComponent<AccessComponent>(actor);
        accessSystem.TryAddGroups(actor, [], access);
        access.Tags.Add(CentralCommandAccess);
        entMan.Dirty(actor, access);
    }
}
