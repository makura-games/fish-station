using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._Fish.ObrCall;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Systems;
using Content.Shared._Fish.ObrCall;
using Content.Shared._Sunrise.Shuttles;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.ObrCall;

[TestFixture]
[TestOf(typeof(ObrCallSystem))]
public sealed class ObrCallIntegrationTests
{
    private static readonly ProtoId<ObrTeamPrototype> AmberId = "ObrAmber";
    private static readonly ProtoId<ObrTeamPrototype> RedId = "ObrRed";
    private static readonly ProtoId<ObrTeamPrototype> GammaId = "ObrGamma";
    private static readonly ProtoId<ObrTeamPrototype> CburnId = "ObrCburn";
    private static readonly EntProtoId CentCommConsoleId = "ComputerObrCentCommConsole";
    private static readonly EntProtoId StationConsoleId = "ComputerObrStationConsole";
    private static readonly EntProtoId AmberRuleId = "FishObrShuttleAmber";
    private static readonly EntProtoId MissionRoleId = "MindRoleObrMission";
    private static readonly ProtoId<ObrCallSettingsPrototype> SettingsId = "DefaultObrCallSettings";
    private static readonly EntProtoId StandardStationId = "StandardNanotrasenStation";

    [Test]
    public async Task PrototypesExistAndGammaNotOnStationList()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            Assert.That(proto.HasIndex(AmberId), Is.True);
            Assert.That(proto.HasIndex(RedId), Is.True);
            Assert.That(proto.HasIndex(GammaId), Is.True);
            Assert.That(proto.HasIndex(CburnId), Is.True);

            Assert.That(proto.HasIndex(CentCommConsoleId), Is.True);
            Assert.That(proto.HasIndex(StationConsoleId), Is.True);
            Assert.That(proto.HasIndex(AmberRuleId), Is.True);
            Assert.That(proto.HasIndex(MissionRoleId), Is.True);
            Assert.That(proto.HasIndex(SettingsId), Is.True);
            Assert.That(proto.Index(SettingsId).ArrivalDistance, Is.EqualTo(1500f));
            Assert.That(proto.Index(SettingsId).CentCommArrivalDistance, Is.EqualTo(100f));
            Assert.That(proto.Index(SettingsId).EarliestCallTime, Is.EqualTo(TimeSpan.FromMinutes(30)));

            var gamma = proto.Index(GammaId);
            Assert.That(gamma.StationAvailable, Is.False);
            Assert.That(gamma.CentCommAvailable, Is.True);

            Assert.That(proto.Index(AmberId).StationCost, Is.EqualTo(100000));
            Assert.That(proto.Index(RedId).StationCost, Is.EqualTo(200000));
            Assert.That(proto.Index(CburnId).StationCost, Is.EqualTo(200000));

            Assert.That(proto.Index(AmberId).CryoRoleSpawners, Has.Count.EqualTo(7));
            var redSpawners = proto.Index(RedId).CryoRoleSpawners;
            Assert.That(redSpawners, Has.Count.EqualTo(8));
            Assert.That(redSpawners.Count(s => s.Spawner == "PlayerBorgChassisERTBattery"), Is.EqualTo(1));

            var gammaSpawners = proto.Index(GammaId).CryoRoleSpawners;
            Assert.That(gammaSpawners, Has.Count.EqualTo(8));
            Assert.That(gammaSpawners.Count(s => s.Spawner == "PlayerBorgChassisERTBattery"), Is.EqualTo(1));

            var cburnSpawners = proto.Index(CburnId).CryoRoleSpawners;
            Assert.That(cburnSpawners, Has.Count.EqualTo(12));
            Assert.That(cburnSpawners.Count(s => s.Spawner == "FishRandomHumanoidSpawnerCBURNLeader"), Is.EqualTo(1));
            Assert.That(cburnSpawners.Count(s => s.Spawner == "RandomHumanoidSpawnerCBURNUnit"), Is.EqualTo(10));
            Assert.That(cburnSpawners.Count(s => s.Spawner == "PlayerBorgChassisERTBattery"), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TryGetCentCommGrid_StandaloneCentCommPrefersNonShuttleGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<MapSystem>();
        var stationSys = server.System<StationSystem>();
        var obrSys = server.System<ObrCallSystem>();

        var mapId = MapId.Nullspace;
        var shuttleGridUid = EntityUid.Invalid;
        var mainGridUid = EntityUid.Invalid;
        var station = EntityUid.Invalid;

        try
        {
            await server.WaitPost(() =>
            {
                mapSys.CreateMap(out mapId);

                // Задаём шаттлу заведомо большую площадь (связный 4x4, чтобы не сработал grid-split),
                // чтобы проверить приоритет отсутствия CentCommShuttleComponent над LocalAABB.
                var shuttleGrid = mapSys.CreateGridEntity(mapId);
                for (var x = 0; x < 4; x++)
                {
                    for (var y = 0; y < 4; y++)
                    {
                        mapSys.SetTile(shuttleGrid, new Vector2i(x, y), new Tile(1));
                    }
                }
                entMan.EnsureComponent<ShuttleComponent>(shuttleGrid);
                entMan.EnsureComponent<CentCommShuttleComponent>(shuttleGrid);
                shuttleGridUid = shuttleGrid.Owner;

                var mainGrid = mapSys.CreateGridEntity(mapId);
                mapSys.SetTile(mainGrid, Vector2i.Zero, new Tile(1));
                mainGridUid = mainGrid.Owner;

                station = entMan.Spawn("NanotrasenCentralCommand");
                stationSys.AddGridToStation(station, shuttleGrid);
                stationSys.AddGridToStation(station, mainGrid);
            });

            await server.WaitAssertion(() =>
            {
                var shuttleAabb = entMan.GetComponent<MapGridComponent>(shuttleGridUid).LocalAABB;
                var mainAabb = entMan.GetComponent<MapGridComponent>(mainGridUid).LocalAABB;
                Assert.That(shuttleAabb.Width * shuttleAabb.Height, Is.GreaterThan(mainAabb.Width * mainAabb.Height));

                Assert.That(obrSys.TryGetCentCommGrid(out var resolvedGrid), Is.True);
                Assert.That(resolvedGrid, Is.EqualTo(mainGridUid));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                if (station.Valid && entMan.EntityExists(station))
                    entMan.DeleteEntity(station);

                if (mapId != MapId.Nullspace && mapSys.MapExists(mapId))
                    mapSys.DeleteMap(mapId);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StandardNanotrasenStation_HasMainStationAndCentCommLink()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var stationProto = server.ProtoMan.Index(StandardStationId);
            Assert.That(stationProto.Components.ContainsKey("MainStation"), Is.True);
            Assert.That(stationProto.Components.ContainsKey("StationCentComm"), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
