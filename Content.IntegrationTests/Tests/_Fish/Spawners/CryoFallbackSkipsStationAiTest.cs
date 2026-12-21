#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Sunrise.StationCentComm;
using Content.Server.Spawners.Components;
using Content.Server.Spawners.EntitySystems;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Spawners;

/// <summary>
/// Регрессия: cryo-fallback не должен выбирать PlayerStationAi (job: StationAi)
/// как точку для обычных ролей.
/// </summary>
[TestFixture]
[NonParallelizable]
[TestOf(typeof(SpawnPointSystem))]
public sealed class CryoFallbackSkipsStationAiTest
{
    private static readonly ProtoId<JobPrototype> PassengerJob = "Passenger";

    [Test]
    public async Task CryoFallback_SkipsStationAiCore_ForUnrelatedJob()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            Map = PoolManager.TestStation,
        });

        var server = pair.Server;
        var entMan = server.EntMan;
        var stationSystem = server.System<StationSystem>();
        var spawning = server.System<StationSpawningSystem>();

        try
        {
            await server.WaitIdleAsync();

            await server.WaitAssertion(() =>
            {
                var ordinaryStation = GetOrdinaryStation(entMan, stationSystem);

                var aiCoreCoords = new List<EntityCoordinates>();
                var toDelete = new List<EntityUid>();

                var cryoQuery = entMan.EntityQueryEnumerator<ContainerSpawnPointComponent, TransformComponent>();
                while (cryoQuery.MoveNext(out var uid, out var cryo, out var xform))
                {
                    if (stationSystem.GetOwningStation(uid, xform) != ordinaryStation)
                        continue;

                    // Оставляем только job-specific ядро ИИ; обычные крио убираем.
                    if (cryo.Job == null)
                    {
                        toDelete.Add(uid);
                        continue;
                    }

                    if (cryo.Job == "StationAi")
                        aiCoreCoords.Add(xform.Coordinates);
                }

                Assert.That(aiCoreCoords, Is.Not.Empty,
                    "На тестовой станции должен быть PlayerStationAi с ContainerSpawnPoint.");

                var spawnQuery = entMan.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
                while (spawnQuery.MoveNext(out var uid, out var spawnPoint, out var xform))
                {
                    if (stationSystem.GetOwningStation(uid, xform) != ordinaryStation)
                        continue;

                    if (spawnPoint.Job == PassengerJob || spawnPoint.SpawnType == SpawnPointType.LateJoin)
                        toDelete.Add(uid);
                }

                foreach (var uid in toDelete)
                    entMan.DeleteEntity(uid);

                var mob = spawning.SpawnPlayerCharacterOnStation(
                    ordinaryStation,
                    PassengerJob,
                    new HumanoidCharacterProfile(),
                    spawnPointType: SpawnPointType.Job);

                Assert.That(mob, Is.Not.Null);
                Assert.That(entMan.EntityExists(mob!.Value), Is.True);

                var mobXform = entMan.GetComponent<TransformComponent>(mob.Value);
                foreach (var aiCoords in aiCoreCoords)
                {
                    Assert.That(mobXform.Coordinates, Is.Not.EqualTo(aiCoords),
                        "Cryo-fallback не должен спавнить обычную роль на ядре ИИ.");
                }

                entMan.DeleteEntity(mob.Value);
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }

    private static EntityUid GetOrdinaryStation(IEntityManager entityManager, StationSystem stationSystem)
    {
        var stations = stationSystem.GetStations().ToArray();
        var centCommMapId = stations
            .Select(station => entityManager.TryGetComponent<StationCentCommComponent>(station, out var link)
                ? link.MapId
                : MapId.Nullspace)
            .FirstOrDefault(mapId => mapId != MapId.Nullspace);

        return stations.Single(station =>
        {
            if (!entityManager.HasComponent<StationJobsComponent>(station))
                return false;

            if (centCommMapId == MapId.Nullspace)
                return true;

            var grids = entityManager.GetComponent<StationDataComponent>(station).Grids;
            return grids.Count == 0 || grids.Any(grid =>
                entityManager.GetComponent<TransformComponent>(grid).MapID != centCommMapId);
        });
    }
}
