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
/// Регрессия: Fish cryo-fallback не должен уводить роли ЦК со станции ЦК.
/// </summary>
[TestFixture]
[NonParallelizable]
[TestOf(typeof(SpawnPointSystem))]
public sealed class CentCommJobSpawnFallbackTest
{
    private static readonly ProtoId<JobPrototype> CentCommOperatorJob = "CentCommOperator";

    [Test]
    public async Task CentCommOperator_SpawnsOnCentCommStation_NotMainStation()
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
                Assert.That(server.ProtoMan.HasIndex(CentCommOperatorJob), Is.True);

                var (centCommStation, ordinaryStation, centCommMapId) = GetStations(entMan, stationSystem);

                var hasJobSpawn = false;
                var spawnQuery = entMan.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
                while (spawnQuery.MoveNext(out var uid, out var spawnPoint, out var xform))
                {
                    if (spawnPoint.SpawnType != SpawnPointType.Job || spawnPoint.Job != CentCommOperatorJob)
                        continue;

                    if (stationSystem.GetOwningStation(uid, xform) != centCommStation)
                        continue;

                    hasJobSpawn = true;
                    break;
                }

                Assert.That(hasJobSpawn, Is.True,
                    "На станции ЦК должен быть SpawnPoint для CentCommOperator.");

                var mob = spawning.SpawnPlayerCharacterOnStation(
                    centCommStation,
                    CentCommOperatorJob,
                    new HumanoidCharacterProfile(),
                    spawnPointType: SpawnPointType.Job);

                Assert.That(mob, Is.Not.Null);
                Assert.That(entMan.EntityExists(mob!.Value), Is.True);

                var mobXform = entMan.GetComponent<TransformComponent>(mob.Value);
                Assert.That(mobXform.MapID, Is.EqualTo(centCommMapId),
                    "Оператор ЦК должен появиться на карте ЦК.");

                var owningStation = stationSystem.GetOwningStation(mob.Value, mobXform);
                Assert.That(owningStation, Is.EqualTo(centCommStation),
                    "Оператор ЦК должен принадлежать станции ЦК, а не основной станции.");
                Assert.That(owningStation, Is.Not.EqualTo(ordinaryStation));

                // Не на гридах основной станции.
                var ordinaryGrids = entMan.GetComponent<StationDataComponent>(ordinaryStation).Grids;
                Assert.That(mobXform.GridUid, Is.Not.Null);
                Assert.That(ordinaryGrids.Contains(mobXform.GridUid!.Value), Is.False,
                    "Оператор ЦК не должен оказаться на гриде основной станции (крио-fallback).");

                entMan.DeleteEntity(mob.Value);
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }

    [Test]
    public async Task CentCommOperator_WithoutJobSpawn_StaysOnCentComm_NotMainCryo()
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
                var (centCommStation, ordinaryStation, centCommMapId) = GetStations(entMan, stationSystem);

                // Убираем job-спавнеры оператора ЦК, чтобы сработал fallback.
                var toDelete = new List<EntityUid>();
                var spawnQuery = entMan.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
                while (spawnQuery.MoveNext(out var uid, out var spawnPoint, out _))
                {
                    if (spawnPoint.Job == CentCommOperatorJob)
                        toDelete.Add(uid);
                }

                foreach (var uid in toDelete)
                    entMan.DeleteEntity(uid);

                var mob = spawning.SpawnPlayerCharacterOnStation(
                    centCommStation,
                    CentCommOperatorJob,
                    new HumanoidCharacterProfile(),
                    spawnPointType: SpawnPointType.Job);

                Assert.That(mob, Is.Not.Null);
                Assert.That(entMan.EntityExists(mob!.Value), Is.True);

                var mobXform = entMan.GetComponent<TransformComponent>(mob.Value);
                Assert.That(mobXform.MapID, Is.EqualTo(centCommMapId),
                    "Даже без job-спавна оператор ЦК не должен улетать на основную станцию.");

                var owningStation = stationSystem.GetOwningStation(mob.Value, mobXform);
                Assert.That(owningStation, Is.EqualTo(centCommStation));
                Assert.That(owningStation, Is.Not.EqualTo(ordinaryStation));

                var ordinaryGrids = entMan.GetComponent<StationDataComponent>(ordinaryStation).Grids;
                Assert.That(mobXform.GridUid, Is.Not.Null);
                Assert.That(ordinaryGrids.Contains(mobXform.GridUid!.Value), Is.False,
                    "Fallback не должен выбирать крио основной станции для роли ЦК.");

                entMan.DeleteEntity(mob.Value);
            });
        }
        finally
        {
            await pair.CleanReturnAsync();
        }
    }

    private static (EntityUid CentCommStation, EntityUid OrdinaryStation, MapId CentCommMapId) GetStations(
        IEntityManager entityManager,
        StationSystem stationSystem)
    {
        var stations = stationSystem.GetStations().ToArray();
        var centCommMapId = stations
            .Select(station => entityManager.TryGetComponent<StationCentCommComponent>(station, out var link)
                ? link.MapId
                : MapId.Nullspace)
            .First(mapId => mapId != MapId.Nullspace);

        var centCommStation = stations.Single(station =>
        {
            var grids = entityManager.GetComponent<StationDataComponent>(station).Grids;
            return grids.Count > 0 && grids.All(grid =>
                entityManager.GetComponent<TransformComponent>(grid).MapID == centCommMapId);
        });

        var ordinaryStation = stations.Single(station =>
            station != centCommStation &&
            entityManager.HasComponent<StationJobsComponent>(station));

        return (centCommStation, ordinaryStation, centCommMapId);
    }
}
