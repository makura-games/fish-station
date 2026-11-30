using System.Linq;
using Content.Server._Fish.ObrNadzor;
using Content.Server.Power.Components;
using Content.Server.Station.Systems;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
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
    private static readonly ProtoId<AlertLevelPrototype> SierraLevelId = "Sierra";
    private static readonly ProtoId<RadioChannelPrototype> SecurityChannelId = "Security";
    private static readonly ProtoId<RadioChannelPrototype> CommonChannelId = "Common";
    private static readonly ProtoId<RadioChannelPrototype> SyndicateChannelId = "Syndicate";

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
            Assert.That(proto.HasIndex(SierraLevelId));
        });

        await server.WaitPost(() =>
        {
            console = entMan.Spawn(ConsoleId);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ObrNadzorConsoleComponent>(console));

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.BlackoutDuration, Is.EqualTo(TimeSpan.FromSeconds(20)));
            Assert.That(comp.LockdownDelay, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(comp.OversightAlertLevel, Is.EqualTo(NadzorLevelId));
            Assert.That(comp.LockdownAlertLevel, Is.EqualTo(SierraLevelId));
            Assert.That(comp.RemoteEntityProto, Is.EqualTo(EyeId));
        });

        await server.WaitPost(() => entMan.DeleteEntity(console));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DestroyingConsoleClearsEyeSession()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var eye = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            console = entMan.Spawn(ConsoleId);
            actor = entMan.Spawn(EyeId);
            eye = entMan.Spawn(EyeId);

            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.OperatorBody = actor;
            comp.RemoteEntity = entMan.GetNetEntity(eye);

            entMan.EnsureComponent<RelayInputMoverComponent>(actor);
            entMan.EnsureComponent<StationAiOverlayComponent>(actor);

            var session = entMan.EnsureComponent<ObrNadzorSessionComponent>(actor);
            session.Console = console;

            var marker = entMan.EnsureComponent<ObrNadzorEyeComponent>(eye);
            marker.Console = console;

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
        });

        await server.WaitPost(() => entMan.DeleteEntity(actor));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TakeoverWithoutSierraTriggersBlackoutLockdownAndAiCapabilities()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var nadzor = server.System<ObrNadzorSystem>();
        var alertLevel = server.System<AlertLevelSystem>();
        var accessReader = server.System<AccessReaderSystem>();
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
            consoleComp.LockdownDelay = TimeSpan.FromSeconds(0.75);

            actor = entMan.SpawnEntity("MobHuman", consoleCoords);

            var beaconNet = entMan.GetNetEntity(beacon);
            Assert.That(nadzor.TrySelectBeacon((console, consoleComp), actor, beaconNet), Is.True);
            Assert.That(nadzor.TryStartTakeover((console, consoleComp), actor), Is.True);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(consoleComp.RemoteEntity, Is.Not.Null);
            Assert.That(alertLevel.IsLevelActive(station, "FishNadzor"), Is.True);
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.False);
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

            // Проверка фильтрации карты для перехваченного канала (пропускаем карту глаза, отсекаем чужую карту).
            var secProto = server.ProtoMan.Index(SecurityChannelId);
            var stationAttempt = new RadioReceiveAttemptEvent(secProto, beacon, actor);
            entMan.EventBus.RaiseLocalEvent(actor, ref stationAttempt, broadcast: true);
            Assert.That(stationAttempt.Cancelled, Is.False);

            var foreignAttempt = new RadioReceiveAttemptEvent(secProto, foreignSource, actor);
            entMan.EventBus.RaiseLocalEvent(actor, ref foreignAttempt, broadcast: true);
            Assert.That(foreignAttempt.Cancelled, Is.True);

            var doorReader = entMan.GetComponent<AccessReaderComponent>(lockedDoor);
            Assert.That(accessReader.IsAllowed(actor, lockedDoor, doorReader), Is.True);
        });

        // После завершения блэкаута, но до истечения задержки локдауна — свет возвращён, Sierra ещё не введена.
        await pair.RunSeconds(0.45f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(alertLevel.IsLevelActive(station, "Sierra"), Is.False);
        });

        // После истечения задержки локдауна — Sierra автоматически активна.
        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(alertLevel.IsLevelActive(station, "Sierra"), Is.True);
        });

        // Снятие контроля полностью очищает временные возможности и доступ.
        await server.WaitPost(() =>
        {
            var consoleComp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(nadzor.TryReleaseSession((console, consoleComp), actor), Is.True);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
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
    public async Task TakeoverWhenSierraActiveSkipsBlackoutAndOverlappingBlackoutExtends()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var nadzor = server.System<ObrNadzorSystem>();
        var alertLevel = server.System<AlertLevelSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMap = await pair.CreateTestMap();
        var consoleMap = await pair.CreateTestMap();
        var station = EntityUid.Invalid;
        var console1 = EntityUid.Invalid;
        var console2 = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var beacon = EntityUid.Invalid;
        var apc = EntityUid.Invalid;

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
            comp1.LockdownDelay = TimeSpan.FromSeconds(10);

            console2 = entMan.SpawnEntity(ConsoleId, consoleCoords);
            var comp2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);
            comp2.BlackoutDuration = TimeSpan.FromSeconds(0.5);
            comp2.LockdownDelay = TimeSpan.FromSeconds(10);

            actor = entMan.SpawnEntity("MobHuman", consoleCoords);

            // 1) При уже активном коде Надзор (FishNadzor) — блэкаут НЕ запускается.
            Assert.That(alertLevel.TrySetAdditionalLevel(station, "FishNadzor", true, playSound: false, announce: false, force: true), Is.True);
            Assert.That(alertLevel.TrySetAdditionalLevel(station, "Sierra", true, playSound: false, announce: false, force: true), Is.True);

            var beaconNet = entMan.GetNetEntity(beacon);
            Assert.That(nadzor.TrySelectBeacon((console1, comp1), actor, beaconNet), Is.True);
            Assert.That(nadzor.TryStartTakeover((console1, comp1), actor), Is.True);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.True);
        });

        await server.WaitPost(() =>
        {
            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            Assert.That(nadzor.TryReleaseSession((console1, comp1), actor), Is.True);
        });

        await pair.RunTicksSync(1);

        await server.WaitPost(() =>
        {
            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);

            // Снимаем FishNadzor и Sierra и проверяем пересекающиеся блэкауты от двух консолей.
            Assert.That(alertLevel.TrySetAdditionalLevel(station, "FishNadzor", false, playSound: false, announce: false, force: true), Is.True);
            Assert.That(alertLevel.TrySetAdditionalLevel(station, "Sierra", false, playSound: false, announce: false, force: true), Is.True);

            var beaconNet = entMan.GetNetEntity(beacon);
            Assert.That(nadzor.TrySelectBeacon((console1, comp1), actor, beaconNet), Is.True);
            Assert.That(nadzor.TryStartTakeover((console1, comp1), actor), Is.True);
        });

        // Прошла половина первого блэкаута (0.3s из 0.5s), снимаем FishNadzor и запускаем второй блэкаут на 0.5s.
        await pair.RunSeconds(0.3f);

        await server.WaitPost(() =>
        {
            var comp1 = entMan.GetComponent<ObrNadzorConsoleComponent>(console1);
            Assert.That(nadzor.TryReleaseSession((console1, comp1), actor), Is.True);
            Assert.That(alertLevel.TrySetAdditionalLevel(station, "FishNadzor", false, playSound: false, announce: false, force: true), Is.True);
        });

        await pair.RunTicksSync(1);

        await server.WaitPost(() =>
        {
            var comp2 = entMan.GetComponent<ObrNadzorConsoleComponent>(console2);
            var beaconNet = entMan.GetNetEntity(beacon);
            Assert.That(nadzor.TrySelectBeacon((console2, comp2), actor, beaconNet), Is.True);
            Assert.That(nadzor.TryStartTakeover((console2, comp2), actor), Is.True);
        });

        // Ещё через 0.3s первый таймер (0.6s > 0.5s) уже бы истёк, но второй ещё активен -> свет должен оставаться выключенным.
        await pair.RunSeconds(0.3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.False);
        });

        // После истечения продлённого дедлайна — свет восстанавливается.
        await pair.RunSeconds(0.35f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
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
        var nadzor = server.System<ObrNadzorSystem>();
        var mobState = server.System<MobStateSystem>();
        var stationSys = server.System<StationSystem>();

        var stationMap = await pair.CreateTestMap();
        var station = EntityUid.Invalid;
        var console = EntityUid.Invalid;
        var actor = EntityUid.Invalid;
        var beacon = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            station = stationSys.InitializeNewStation(
                new StationConfig { StationPrototype = "StandardNanotrasenStation", StationComponentOverrides = new() },
                [stationMap.Grid.Owner]);

            entMan.EnsureComponent<NavMapComponent>(stationMap.Grid.Owner);
            var coords = stationMap.GridCoords;

            beacon = entMan.SpawnEntity(null, coords);
            entMan.EnsureComponent<NavMapBeaconComponent>(beacon);

            console = entMan.SpawnEntity(ConsoleId, coords);
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            comp.BlackoutDuration = TimeSpan.Zero;
            comp.LockdownDelay = TimeSpan.FromSeconds(30);

            actor = entMan.SpawnEntity("MobHuman", coords);
            var session = playerMan.Sessions.First();
            playerMan.SetAttachedEntity(session, actor);

            var beaconNet = entMan.GetNetEntity(beacon);
            Assert.That(nadzor.TrySelectBeacon((console, comp), actor, beaconNet), Is.True);
            Assert.That(comp.Opener, Is.EqualTo(actor));

            // 1) Отключение игрока до takeover сбрасывает Opener.
            playerMan.SetAttachedEntity(session, null);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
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

            Assert.That(nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon)), Is.True);
            Assert.That(nadzor.TryStartTakeover((console, comp), actor), Is.True);

            var powerEv = new PowerChangedEvent(false, 0);
            entMan.EventBus.RaiseLocalEvent(console, ref powerEv);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.RemoteEntity, Is.Null);
            Assert.That(comp.OperatorBody, Is.Null);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
        });

        // 3) Смерть оператора завершает активную сессию.
        await server.WaitPost(() =>
        {
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(nadzor.TrySelectBeacon((console, comp), actor, entMan.GetNetEntity(beacon)), Is.True);
            Assert.That(nadzor.TryStartTakeover((console, comp), actor), Is.True);

            mobState.ChangeMobState(actor, MobState.Dead);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<ObrNadzorConsoleComponent>(console);
            Assert.That(comp.RemoteEntity, Is.Null);
            Assert.That(comp.OperatorBody, Is.Null);
            Assert.That(entMan.HasComponent<ObrNadzorOperatorComponent>(actor), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
