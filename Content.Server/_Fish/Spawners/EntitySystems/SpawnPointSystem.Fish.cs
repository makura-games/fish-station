using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Server.Spawners.EntitySystems;

public sealed partial class SpawnPointSystem
{
    /// <summary>
    /// Если на станции нет LateJoin SpawnPoint, ставим игрока у крио
    /// (ContainerSpawnPoint), а не на случайную точку с ЦК.
    /// </summary>
    private void AddFishStationCryoFallbackPositions(PlayerSpawningEvent args, List<EntityCoordinates> possiblePositions)
    {
        if (possiblePositions.Count > 0 || args.DesiredSpawnPointType == SpawnPointType.Observer)
            return;

        if (args.Station is not { } station)
            return;

        var points = EntityQueryEnumerator<ContainerSpawnPointComponent, TransformComponent>();
        while (points.MoveNext(out var uid, out _, out var xform))
        {
            if (_stationSystem.GetOwningStation(uid, xform) != station)
                continue;

            possiblePositions.Add(xform.Coordinates);
        }

        if (possiblePositions.Count > 0)
        {
            Log.Warning(
                $"No spawn point for job {args.Job} on station {ToPrettyString(station)}, using cryo container fallback. RunLevel: {_gameTicker.RunLevel}");
        }
    }
}
