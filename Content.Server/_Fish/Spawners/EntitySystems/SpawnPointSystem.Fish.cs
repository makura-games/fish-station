using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Server.Spawners.EntitySystems;

public sealed partial class SpawnPointSystem
{
    /// <summary>
    /// Если на станции нет подходящего Job/LateJoin маркера:
    /// 1) крио (ContainerSpawnPoint) этой станции;
    /// 2) любая не-observer точка этой же станции (чтобы роли ЦК оставались на ЦК).
    /// Глобальный backup с чужой карты не используется, пока есть свои точки.
    /// </summary>
    private void AddFishStationCryoFallbackPositions(PlayerSpawningEvent args, List<EntityCoordinates> possiblePositions)
    {
        if (possiblePositions.Count > 0 || args.DesiredSpawnPointType == SpawnPointType.Observer)
            return;

        if (args.Station is not { } station)
            return;

        var cryoPoints = EntityQueryEnumerator<ContainerSpawnPointComponent, TransformComponent>();
        while (cryoPoints.MoveNext(out var uid, out _, out var xform))
        {
            if (_stationSystem.GetOwningStation(uid, xform) != station)
                continue;

            possiblePositions.Add(xform.Coordinates);
        }

        if (possiblePositions.Count > 0)
        {
            Log.Warning(
                $"No spawn point for job {args.Job} on station {ToPrettyString(station)}, using cryo container fallback. RunLevel: {_gameTicker.RunLevel}");
            return;
        }

        var spawnPoints = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (spawnPoints.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (spawnPoint.SpawnType == SpawnPointType.Observer)
                continue;

            if (_stationSystem.GetOwningStation(uid, xform) != station)
                continue;

            possiblePositions.Add(xform.Coordinates);
        }

        if (possiblePositions.Count > 0)
        {
            Log.Warning(
                $"No spawn point for job {args.Job} on station {ToPrettyString(station)}, using same-station spawn fallback. RunLevel: {_gameTicker.RunLevel}");
        }
    }
}
