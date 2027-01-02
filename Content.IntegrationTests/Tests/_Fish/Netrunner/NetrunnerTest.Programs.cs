using System.Collections.Generic;
using System.Numerics;
using Content.Server._Fish.Netrunner;
using Content.Server.Body.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._Fish.Netrunner;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Buckle;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.Implants;
using Content.Shared.Power.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Content.Shared.UserInterface;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Netrunner;

public sealed partial class NetrunnerTest
{
    private static readonly ProtoId<NetrunnerAbilityPrototype> PortBreachAbility = "FishNetrunnerPortBreach";
    private static readonly ProtoId<NetrunnerAbilityPrototype> RemoteConsoleAbility = "FishNetrunnerRemoteConsole";
    private static readonly ProtoId<NetrunnerAbilityPrototype> PowerCutAbility = "FishNetrunnerPowerCut";
    private static readonly ProtoId<NetrunnerAbilityPrototype> GridOverloadAbility = "FishNetrunnerGridOverload";

    [Test]
    public async Task PortBreachUnlocksRestrictedConsoleAndAwardsOneLinkLocallyOnly()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid secondUser = default;
        EntityUid implant = default;
        EntityUid secondImplant = default;
        EntityUid console = default;
        EntityUid secondConsole = default;
        EntityUid mindshieldMob = default;
        EntityUid mindshieldMobSecond = default;
        EntityUid borgMob = default;
        bool roundstartUnlocked = false;
        bool consoleBreached = false;
        bool consoleRepeatAllowed = true;
        bool borgWithoutMindshieldAllowed = true;
        bool mindshieldBreached = false;
        bool mindshieldRepeatAllowed = true;
        bool otherScriptFirstSucceeded = false;
        bool portBreachAfterOtherSucceeded = false;
        bool secondNetrunnerBreachedSameMob = false;
        bool remoteAllowed = true;
        float traceAfterConsoleBreach = 0f;
        int linksAfterOtherScriptFirst = 0;

        await Server.WaitPost(() =>
        {
            var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.EnsureComponent<StationMemberComponent>(map.Grid).Station = station;
            var mapSys = SEntMan.System<SharedMapSystem>();
            for (var i = 1; i <= 3; i++)
                mapSys.SetTile(map.Grid, map.Grid.Comp,
                    new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX * i), map.Tile.Tile);
            mapSys.SetTile(map.Grid, map.Grid.Comp,
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitY), map.Tile.Tile);
            mapSys.SetTile(map.Grid, map.Grid.Comp,
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + new Vector2(1, 1)), map.Tile.Tile);
            mapSys.SetTile(map.Grid, map.Grid.Comp,
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position - Vector2.UnitY), map.Tile.Tile);
            mapSys.SetTile(map.Grid, map.Grid.Comp,
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position - Vector2.UnitX), map.Tile.Tile);

            user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
            implant = SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(user, "FishNetrunnerImplant")!.Value;
            SEntMan.System<TagSystem>().AddTag(user, InstantDoAftersTag);

            secondUser = SEntMan.SpawnEntity("MobHuman",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position - Vector2.UnitX));
            SEntMan.RemoveComponent<RespiratorComponent>(secondUser);
            secondImplant = SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(secondUser, "FishNetrunnerImplant")!.Value;
            SEntMan.System<TagSystem>().AddTag(secondUser, InstantDoAftersTag);

            console = SEntMan.SpawnEntity("ComputerResearchAndDevelopment",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX));
            SetPowered(console);

            secondConsole = SEntMan.SpawnEntity("ComputerResearchAndDevelopment",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX * 2));
            SetPowered(secondConsole);

            mindshieldMob = SEntMan.SpawnEntity("MobHuman",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitY));
            SEntMan.RemoveComponent<RespiratorComponent>(mindshieldMob);
            SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(mindshieldMob, "MindShieldImplant");

            mindshieldMobSecond = SEntMan.SpawnEntity("MobHuman",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + new Vector2(1, 1)));
            SEntMan.RemoveComponent<RespiratorComponent>(mindshieldMobSecond);
            SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(mindshieldMobSecond, "MindShieldImplant");

            borgMob = SEntMan.SpawnEntity("PlayerBorgBattery",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position - Vector2.UnitY));
        });

        await Pair.RunTicksSync(2);

        await Server.WaitPost(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var secondResources = SEntMan.GetComponent<NetrunnerImplantComponent>(secondImplant);
            var system = SEntMan.System<NetrunnerSystem>();

            roundstartUnlocked = resources.UnlockedAbilities.Contains(PortBreachAbility);
            consoleBreached = system.TryStartHack((implant, resources), user, console, PortBreachAbility);
            traceAfterConsoleBreach = resources.Trace;
            consoleRepeatAllowed = system.TryStartHack((implant, resources), user, console, PortBreachAbility);

            // Киборг без защиты разума не должен приниматься «Портовым взломом».
            resources.ReadyAt = TimeSpan.Zero;
            resources.Cooldowns.Clear();
            resources.Ram = resources.MaxRam;
            borgWithoutMindshieldAllowed = system.TryStartHack((implant, resources), user, borgMob, PortBreachAbility);

            // Первый носитель ЗР: «Портовый взлом» сразу приносит +2 связи (5 -> 7).
            resources.ReadyAt = TimeSpan.Zero;
            resources.Cooldowns.Clear();
            resources.Ram = resources.MaxRam;
            mindshieldBreached = system.TryStartHack((implant, resources), user, mindshieldMob, PortBreachAbility);

            resources.ReadyAt = TimeSpan.Zero;
            resources.Cooldowns.Clear();
            resources.Ram = resources.MaxRam;
            mindshieldRepeatAllowed = system.TryStartHack((implant, resources), user, mindshieldMob, PortBreachAbility);

            // Второй носитель ЗР: сначала другой скрипт (+1 связь: 7 -> 8), затем «Портовый взлом» (+1 связь: 8 -> 9).
            resources.UnlockedAbilities.Add(NeuralOverload);
            resources.BurstCount = 0;
            resources.ReadyAt = TimeSpan.Zero;
            resources.Cooldowns.Clear();
            resources.Ram = resources.MaxRam;
            otherScriptFirstSucceeded = system.TryStartHack((implant, resources), user, mindshieldMobSecond, NeuralOverload);
            linksAfterOtherScriptFirst = resources.NeuralLinks;

            resources.BurstCount = 0;
            resources.ReadyAt = TimeSpan.Zero;
            resources.Cooldowns.Clear();
            resources.Ram = resources.MaxRam;
            portBreachAfterOtherSucceeded = system.TryStartHack((implant, resources), user, mindshieldMobSecond, PortBreachAbility);

            // Другой нетраннер должен иметь возможность взломать того же носителя ЗР и получить +2 связи (5 -> 7).
            Server.PlayerMan.SetAttachedEntity(ServerSession!, secondUser);
            secondNetrunnerBreachedSameMob = system.TryStartHack((secondImplant, secondResources), secondUser, mindshieldMob, PortBreachAbility);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);

            var camera = SEntMan.SpawnEntity("SurveillanceCameraEngineering",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX * 2));
            SetPowered(camera);
            var chair = SEntMan.SpawnEntity("FishNetrunnerChair", map.GridCoords);
            SetPowered(chair);
            SEntMan.System<SharedBuckleSystem>().TryBuckle(user, user, chair);
            resources.ReadyAt = TimeSpan.Zero;
            resources.Cooldowns.Clear();
            resources.Ram = resources.MaxRam;
            remoteAllowed = system.TryStartHack((implant, resources), user, secondConsole, PortBreachAbility);
        });

        await Server.WaitAssertion(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var secondResources = SEntMan.GetComponent<NetrunnerImplantComponent>(secondImplant);
            var consoleAccess = SEntMan.GetComponent<AccessReaderComponent>(console);

            Assert.That(roundstartUnlocked, Is.True, "PortBreach must be unlocked at roundstart on implant install.");
            Assert.That(consoleBreached, Is.True);
            Assert.That(consoleAccess.AccessLists, Is.Empty, "PortBreach must clear console access restrictions.");
            Assert.That(traceAfterConsoleBreach, Is.EqualTo(5f).Within(0.5f), "PortBreach must add 5% trace.");
            Assert.That(consoleRepeatAllowed, Is.False, "Already breached console must not be breachable again while empty.");

            Assert.That(borgWithoutMindshieldAllowed, Is.False, "Borg without mindshield must be rejected by PortBreach.");
            Assert.That(mindshieldBreached, Is.True);
            Assert.That(mindshieldRepeatAllowed, Is.False, "Same netrunner must not breach the same mindshield mob twice.");
            Assert.That(otherScriptFirstSucceeded, Is.True);
            Assert.That(linksAfterOtherScriptFirst, Is.EqualTo(8), "Another script on a new mindshield mob must grant +1 link (7 -> 8).");
            Assert.That(portBreachAfterOtherSucceeded, Is.True);
            Assert.That(resources.NeuralLinks, Is.EqualTo(9), "PortBreach after another script must grant only the remaining +1 link (8 -> 9).");

            Assert.That(secondNetrunnerBreachedSameMob, Is.True, "Another netrunner must be able to breach the same mindshield mob.");
            Assert.That(secondResources.NeuralLinks, Is.EqualTo(7), "Second netrunner must receive +2 links from the same mindshield mob (5 -> 7).");

            Assert.That(remoteAllowed, Is.False, "PortBreach must be rejected while in the netrunner chair.");
        });
    }

    [Test]
    public async Task PortBreachRestoresAccessAfterDurationUnlessEmaggedOrReconfigured()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid implant = default;
        EntityUid consoleAutoRestore = default;
        EntityUid consoleEmagged = default;
        EntityUid consoleManual = default;
        bool breachedFar = false;
        bool breachedEmag = false;
        bool breachedManual = false;
        bool realEmagHandled = false;

        await Server.WaitPost(() =>
        {
            var mapSys = SEntMan.System<SharedMapSystem>();
            for (var i = 1; i <= 5; i++)
                mapSys.SetTile(map.Grid, map.Grid.Comp,
                    new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX * i), map.Tile.Tile);
            mapSys.SetTile(map.Grid, map.Grid.Comp,
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitY), map.Tile.Tile);
            mapSys.SetTile(map.Grid, map.Grid.Comp,
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position - Vector2.UnitY), map.Tile.Tile);

            user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
            implant = SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(user, "FishNetrunnerImplantDebug")!.Value;
            SEntMan.System<TagSystem>().AddTag(user, InstantDoAftersTag);

            // Проверяем увеличенную дистанцию (5 тайлов, раньше было 2).
            consoleAutoRestore = SEntMan.SpawnEntity("ComputerResearchAndDevelopment",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX * 5));
            SetPowered(consoleAutoRestore);

            consoleEmagged = SEntMan.SpawnEntity("ComputerResearchAndDevelopment",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitY));
            SetPowered(consoleEmagged);

            consoleManual = SEntMan.SpawnEntity("ComputerResearchAndDevelopment",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position - Vector2.UnitY));
            SetPowered(consoleManual);

            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var system = SEntMan.System<NetrunnerSystem>();
            breachedFar = system.TryStartHack((implant, resources), user, consoleAutoRestore, PortBreachAbility);
            breachedEmag = system.TryStartHack((implant, resources), user, consoleEmagged, PortBreachAbility);
            breachedManual = system.TryStartHack((implant, resources), user, consoleManual, PortBreachAbility);

            // По второй консоли проводим настоящим AccessBreaker (EmagUid != null).
            var breaker = SEntMan.SpawnEntity("AccessBreakerUnlimited", map.GridCoords);
            var emagEv = new GotEmaggedEvent(user, EmagType.Access, EmagUid: breaker);
            SEntMan.EventBus.RaiseLocalEvent(consoleEmagged, ref emagEv);
            realEmagHandled = emagEv.Handled;

            // На третьей консоли вручную меняем доступ через AccessReaderSystem.
            var manualReader = SEntMan.GetComponent<AccessReaderComponent>(consoleManual);
            SEntMan.System<AccessReaderSystem>().TrySetAccesses((consoleManual, manualReader),
                new List<ProtoId<AccessLevelPrototype>> { "Engineering" });

            // Ускоряем истечение таймера NetrunnerDisruptionComponent на первой консоли.
            if (SEntMan.TryGetComponent<NetrunnerDisruptionComponent>(consoleAutoRestore, out var disruption))
                disruption.EndsAt = SGameTiming.CurTime + TimeSpan.FromSeconds(0.5);
        });

        await Pair.RunSeconds(1.0f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(breachedFar, Is.True, "PortBreach must work at 5 tiles (range 6).");
            Assert.That(breachedEmag, Is.True);
            Assert.That(breachedManual, Is.True);
            Assert.That(realEmagHandled, Is.True, "Real AccessBreaker must override temporary PortBreach.");

            var restoredAccess = SEntMan.GetComponent<AccessReaderComponent>(consoleAutoRestore).AccessLists;
            Assert.That(restoredAccess, Is.Not.Empty, "Untouched console must restore access after breach duration.");

            var emaggedAccess = SEntMan.GetComponent<AccessReaderComponent>(consoleEmagged).AccessLists;
            Assert.That(emaggedAccess, Is.Empty, "Console hit by real AccessBreaker must stay breached.");

            var manualAccess = SEntMan.GetComponent<AccessReaderComponent>(consoleManual).AccessLists;
            Assert.That(manualAccess, Has.Count.EqualTo(1));
            Assert.That(manualAccess[0].Contains("Engineering"), Is.True,
                "Manually reconfigured console must keep its manual access.");
        });
    }

    [Test]
    public async Task RemoteConsoleOpensAndKeepsUiOpenRemotely()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid implant = default;
        EntityUid console = default;
        bool started = false;
        BoundUserInterfaceRangeResult rangeResult = BoundUserInterfaceRangeResult.Fail;

        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp,
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX), map.Tile.Tile);

            user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
            implant = SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(user, "FishNetrunnerImplantDebug")!.Value;
            SEntMan.System<TagSystem>().AddTag(user, InstantDoAftersTag);

            console = SEntMan.SpawnEntity("ComputerId",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX));
            SetPowered(console);

            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            started = SEntMan.System<NetrunnerSystem>().TryStartHack((implant, resources), user, console, RemoteConsoleAbility);

            // Перемещаем пользователя далеко от консоли и проверяем, что BUI открывается и остаётся доступным без ассерта.
            SEntMan.System<SharedTransformSystem>().SetCoordinates(user,
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + new Vector2(20, 0)));
            var activatable = SEntMan.GetComponent<ActivatableUIComponent>(console);
            Assert.That(SEntMan.System<SharedUserInterfaceSystem>().TryOpenUi(console, activatable.Key!, user), Is.True);
            var consoleXform = SEntMan.GetComponent<TransformComponent>(console);
            var userXform = SEntMan.GetComponent<TransformComponent>(user);
            var ev = new BoundUserInterfaceCheckRangeEvent(
                (console, consoleXform),
                activatable.Key!,
                new InterfaceData(),
                (user, userXform));
            SEntMan.EventBus.RaiseLocalEvent(console, ref ev, broadcast: true);
            rangeResult = ev.Result;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(started, Is.True);
            var userComp = SEntMan.GetComponent<NetrunnerUserComponent>(user);
            Assert.That(userComp.RemoteUiTarget, Is.EqualTo(console));
            Assert.That(rangeResult, Is.EqualTo(BoundUserInterfaceRangeResult.Pass));
        });
    }

    [Test]
    public async Task PowerCutDisablesMachineAndApcTemporarilyAndRejectsSmes()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid implant = default;
        EntityUid machine = default;
        EntityUid apc = default;
        EntityUid smes = default;
        bool machineCut = false;
        bool apcCut = false;
        bool smesCut = true;

        await Server.WaitPost(() =>
        {
            var mapSys = SEntMan.System<SharedMapSystem>();
            var machineCoords = new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX);
            var apcCoords = new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitY);
            var smesCoords = new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position - Vector2.UnitX);
            mapSys.SetTile(map.Grid, map.Grid.Comp, machineCoords, map.Tile.Tile);
            mapSys.SetTile(map.Grid, map.Grid.Comp, apcCoords, map.Tile.Tile);
            mapSys.SetTile(map.Grid, map.Grid.Comp, smesCoords, map.Tile.Tile);

            user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
            implant = SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(user, "FishNetrunnerImplantDebug")!.Value;
            SEntMan.System<TagSystem>().AddTag(user, InstantDoAftersTag);

            machine = SEntMan.SpawnEntity("Airlock", machineCoords);
            SetPowered(machine);

            apc = SEntMan.SpawnEntity("APCBasic", apcCoords);
            SEntMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled = true;

            smes = SEntMan.SpawnEntity("SMESBasic", smesCoords);

            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var system = SEntMan.System<NetrunnerSystem>();
            machineCut = system.TryStartHack((implant, resources), user, machine, PowerCutAbility);
            apcCut = system.TryStartHack((implant, resources), user, apc, PowerCutAbility);
            smesCut = system.TryStartHack((implant, resources), user, smes, PowerCutAbility);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(machineCut, Is.True);
            Assert.That(apcCut, Is.True);
            Assert.That(smesCut, Is.False, "PowerCut must reject SMES units.");
            Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(machine).PowerDisabled, Is.True);
            Assert.That(SEntMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.False);
        });

        await Pair.RunSeconds(10.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(machine).PowerDisabled, Is.False);
            Assert.That(SEntMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.True);
        });
    }

    [Test]
    public async Task GridOverloadTripsApcWithEmpWithoutDestroyingIt()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid implant = default;
        EntityUid apc = default;
        EntityUid nearbyCamera = default;
        bool overloaded = false;

        await Server.WaitPost(() =>
        {
            for (var i = 1; i <= 3; i++)
                SEntMan.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp,
                    new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX * i), map.Tile.Tile);

            user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
            implant = SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(user, "FishNetrunnerImplantDebug")!.Value;
            SEntMan.System<TagSystem>().AddTag(user, InstantDoAftersTag);

            apc = SEntMan.SpawnEntity("APCBasic",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX));
            SEntMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled = true;

            nearbyCamera = SEntMan.SpawnEntity("SurveillanceCameraEngineering",
                new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX * 3));
            SetPowered(nearbyCamera);

            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            overloaded = SEntMan.System<NetrunnerSystem>().TryStartHack((implant, resources), user, apc, GridOverloadAbility);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(overloaded, Is.True);
            Assert.That(SEntMan.Deleted(apc), Is.False, "GridOverload must not destroy the APC.");
            Assert.That(SEntMan.GetComponent<ApcComponent>(apc).MainBreakerEnabled, Is.False);
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(nearbyCamera), Is.True, "EMP must hit devices within 4 tiles.");
        });
    }

    [Test]
    public async Task ChairRejectsShuttleAndOtherMapCamerasAndVisionRespectsCameraState()
    {
        var map = await Pair.CreateTestMap();
        var otherMap = await Pair.CreateTestMap();
        EntityUid chair = default;
        EntityUid stationCamera = default;
        EntityUid shuttleCamera = default;
        EntityUid otherMapCamera = default;
        bool stationAllowed = false;
        bool shuttleAllowed = true;
        bool otherMapAllowed = true;
        bool poweredAccessible = false;
        bool unpoweredAccessible = true;

        await Server.WaitPost(() =>
        {
            var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.EnsureComponent<StationMemberComponent>(map.Grid).Station = station;

            // Создаём отдельный грид-шаттл на той же карте и привязываем его к той же станции.
            var mapSys = SEntMan.System<SharedMapSystem>();
            var shuttleGrid = mapSys.CreateGridEntity(map.MapId);
            mapSys.SetTile(shuttleGrid, shuttleGrid.Comp, new Vector2i(0, 0), map.Tile.Tile);
            SEntMan.EnsureComponent<ShuttleComponent>(shuttleGrid);
            SEntMan.EnsureComponent<StationMemberComponent>(shuttleGrid).Station = station;

            SEntMan.EnsureComponent<StationMemberComponent>(otherMap.Grid).Station = station;

            chair = SEntMan.SpawnEntity("FishNetrunnerChair", map.GridCoords);
            SetPowered(chair);

            stationCamera = SEntMan.SpawnEntity("SurveillanceCameraEngineering", map.GridCoords);
            SetPowered(stationCamera);

            shuttleCamera = SEntMan.SpawnEntity("SurveillanceCameraEngineering", new EntityCoordinates(shuttleGrid, Vector2.Zero));
            SetPowered(shuttleCamera);

            otherMapCamera = SEntMan.SpawnEntity("SurveillanceCameraEngineering", otherMap.GridCoords);
            SetPowered(otherMapCamera);

            var user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
            var implant = SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(user, "FishNetrunnerImplantDebug")!.Value;
            SEntMan.System<TagSystem>().AddTag(user, InstantDoAftersTag);
            SEntMan.System<SharedBuckleSystem>().TryBuckle(user, user, chair);

            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var netrunner = SEntMan.System<NetrunnerSystem>();
            resources.NextCameraSwitch = TimeSpan.Zero;
            stationAllowed = netrunner.TrySelectCamera((implant, resources), user, stationCamera);
            resources.NextCameraSwitch = TimeSpan.Zero;
            shuttleAllowed = netrunner.TrySelectCamera((implant, resources), user, shuttleCamera);
            resources.NextCameraSwitch = TimeSpan.Zero;
            otherMapAllowed = netrunner.TrySelectCamera((implant, resources), user, otherMapCamera);

            // Убираем кресло (оно само даёт обзор вокруг себя), чтобы проверять обзор исключительно от камеры.
            SEntMan.DeleteEntity(chair);

            var vision = SEntMan.System<StationAiVisionSystem>();
            var broadphase = SEntMan.GetComponent<BroadphaseComponent>(map.Grid.Owner);
            poweredAccessible = vision.IsAccessible((map.Grid.Owner, broadphase, map.Grid.Comp), map.Tile.GridIndices, fastPath: false);

            // Обесточиваем камеру.
            var powerReceiver = SEntMan.System<PowerReceiverSystem>();
            powerReceiver.SetNeedsPower(stationCamera, true);
            powerReceiver.SetPowerDisabled(stationCamera, true);
        });

        await Pair.RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var vision = SEntMan.System<StationAiVisionSystem>();
            var broadphase = SEntMan.GetComponent<BroadphaseComponent>(map.Grid.Owner);
            unpoweredAccessible = vision.IsAccessible((map.Grid.Owner, broadphase, map.Grid.Comp), map.Tile.GridIndices, fastPath: false);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(stationAllowed, Is.True);
            Assert.That(shuttleAllowed, Is.False, "Chair must not access cameras on shuttle grids.");
            Assert.That(otherMapAllowed, Is.False, "Chair must not access cameras on other maps (CentComm/expeditions).");
            Assert.That(poweredAccessible, Is.True);
            Assert.That(unpoweredAccessible, Is.False, "Unpowered cameras must not provide StationAiVision.");
        });
    }
}
