using System.Numerics;
using Content.Server.Humanoid.Components;
using Content.Server.Humanoid.Systems;
using Content.Server.StationEvents.Components;
using Content.Shared._Fish.ObrCall;
using Content.Shared.Database;
using Content.Shared.Popups;
using Content.Shared.Trigger.Components.Effects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.ObrCall;

public sealed partial class ObrCallSystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private RandomHumanoidSystem _randomHumanoid = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    /// <summary>
    /// Спавнит отряд на мапперских SpawnOnTrigger-точках ЦК (как кнопки), без шаттла.
    /// </summary>
    private bool SpawnObrInCryo(
        ObrTeamPrototype team,
        string mission,
        EntityUid centcommGrid,
        EntityUid actor,
        EntityUid console)
    {
        if (team.CryoRoleSpawners.Count == 0)
        {
            Fail(console, actor, Loc.GetString("obr-call-error-no-cryo-spawns"), purchaseMode: false);
            return false;
        }

        var (pointsBySpawner, pointsByRole) = CollectCryoSpawnPoints(centcommGrid);
        if (pointsBySpawner.Count == 0 && pointsByRole.Count == 0)
        {
            Fail(console, actor, Loc.GetString("obr-call-error-no-cryo-spawns"), purchaseMode: false);
            return false;
        }

        var usedPoints = new HashSet<EntityUid>();
        var spawned = new List<EntityUid>();
        Vector2? teamAnchorWorldPos = null;
        foreach (var entry in team.CryoRoleSpawners)
        {
            if (!TryTakeFreeCryoPoint(entry, pointsBySpawner, pointsByRole, usedPoints, teamAnchorWorldPos, out var point))
            {
                _sawmill.Warning($"OBR cryo: no free CentComm spawn point for role {entry.RoleKey} ({entry.Spawner})");
                continue;
            }

            teamAnchorWorldPos ??= _transform.GetWorldPosition(point);

            if (!TrySpawnCryoMember(entry.Spawner, Transform(point).Coordinates, mission, out var member))
            {
                _sawmill.Warning($"OBR cryo: failed to spawn {entry.Spawner} at {ToPrettyString(point)}");
                continue;
            }

            spawned.Add(member);
        }

        if (spawned.Count == 0)
        {
            Fail(console, actor, Loc.GetString("obr-call-error-no-cryo-spawns"), purchaseMode: false);
            return false;
        }

        var deployment = Spawn(null, new MapCoordinates(default, MapId.Nullspace));
        var cryo = EnsureComp<ObrCryoDeploymentComponent>(deployment);
        cryo.TeamId = team.ID;
        cryo.Mission = mission;
        cryo.SpawnedMembers = spawned;

        _activeCalls[team.ID] = deployment;

        PlayTeamStartAudio(team);

        var teamName = Loc.GetString(team.Name);
        var missionNote = string.IsNullOrWhiteSpace(mission) ? string.Empty : $"; mission: {mission}";
        _adminLog.Add(
            LogType.Action,
            LogImpact.High,
            $"{ToPrettyString(actor)} spawned OBR team {team.ID} in CentComm cryo via {ToPrettyString(console)} ({spawned.Count} members){missionNote}");

        var success = Loc.GetString("obr-call-success-cryo", ("team", teamName));
        if (console.Valid && !Deleted(console))
        {
            _popup.PopupEntity(success, console, actor, PopupType.Medium);
            UpdateUi(console, purchaseMode: false, actor, success);
        }

        // Миссия на ghost-role подтянется через ObrMissionTarget + MindAddedMessage.
        return true;
    }

    private bool TryTakeFreeCryoPoint(
        ObrCryoRoleSpawner entry,
        Dictionary<string, List<EntityUid>> pointsBySpawner,
        Dictionary<string, List<EntityUid>> pointsByRole,
        HashSet<EntityUid> usedPoints,
        Vector2? anchorWorldPos,
        out EntityUid point)
    {
        // Сначала берём точку с точным прототипом отряда; для общих сущностей (например, борг) выбираем ближайшую к лидеру отряда.
        if (pointsBySpawner.TryGetValue(entry.Spawner.Id, out var exactPoints) &&
            TryTakeBestUnusedPoint(exactPoints, usedPoints, anchorWorldPos, out point))
        {
            return true;
        }

        // Фолбэк по RoleKey для совместимости с нестандартными картами/тестами.
        if (pointsByRole.TryGetValue(entry.RoleKey, out var rolePoints) &&
            TryTakeBestUnusedPoint(rolePoints, usedPoints, anchorWorldPos, out point))
        {
            return true;
        }

        point = default;
        return false;
    }

    private bool TryTakeBestUnusedPoint(
        List<EntityUid> candidates,
        HashSet<EntityUid> usedPoints,
        Vector2? anchorWorldPos,
        out EntityUid point)
    {
        var bestIndex = -1;
        var bestDistSq = float.MaxValue;

        for (var i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            if (usedPoints.Contains(candidate))
                continue;

            if (anchorWorldPos == null)
            {
                bestIndex = i;
                break;
            }

            var distSq = (_transform.GetWorldPosition(candidate) - anchorWorldPos.Value).LengthSquared();
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestIndex = i;
            }
        }

        if (bestIndex < 0)
        {
            point = default;
            return false;
        }

        point = candidates[bestIndex];
        usedPoints.Add(point);
        candidates.RemoveAt(bestIndex);
        return true;
    }

    private (Dictionary<string, List<EntityUid>> BySpawner, Dictionary<string, List<EntityUid>> ByRole) CollectCryoSpawnPoints(EntityUid centcommGrid)
    {
        var roleBySpawner = BuildCryoRoleLookup();
        var bySpawner = new Dictionary<string, List<EntityUid>>();
        var byRole = new Dictionary<string, List<EntityUid>>();
        var centcommMapId = TryComp(centcommGrid, out TransformComponent? gridXform)
            ? gridXform.MapID
            : MapId.Nullspace;

        var query = EntityQueryEnumerator<SpawnOnTriggerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var spawn, out var xform))
        {
            var onCentComm = centcommMapId != MapId.Nullspace
                ? xform.MapID == centcommMapId && (xform.GridUid is not { } gridUid || !HasComp<ObrCalledShuttleComponent>(gridUid))
                : xform.GridUid == centcommGrid;

            if (!onCentComm)
                continue;

            var protoId = spawn.Proto.Id;
            if (!roleBySpawner.TryGetValue(protoId, out var roleKey))
                continue;

            if (!bySpawner.TryGetValue(protoId, out var spawnerList))
            {
                spawnerList = new List<EntityUid>();
                bySpawner[protoId] = spawnerList;
            }

            spawnerList.Add(uid);

            if (!byRole.TryGetValue(roleKey, out var roleList))
            {
                roleList = new List<EntityUid>();
                byRole[roleKey] = roleList;
            }

            roleList.Add(uid);
        }

        foreach (var list in bySpawner.Values)
            list.Sort((a, b) => a.CompareTo(b));

        foreach (var list in byRole.Values)
            list.Sort((a, b) => a.CompareTo(b));

        return (bySpawner, byRole);
    }

    /// <summary>
    /// Строит protoId спавнера → RoleKey из всех obrTeam (единственный источник правды).
    /// </summary>
    private Dictionary<string, string> BuildCryoRoleLookup()
    {
        var map = new Dictionary<string, string>();
        foreach (var team in _prototypes.EnumeratePrototypes<ObrTeamPrototype>())
        {
            foreach (var entry in team.CryoRoleSpawners)
            {
                var id = entry.Spawner.Id;
                if (map.TryGetValue(id, out var existing) && existing != entry.RoleKey)
                {
                    _sawmill.Warning($"OBR cryo: spawner {id} mapped to both {existing} and {entry.RoleKey}");
                    continue;
                }

                map[id] = entry.RoleKey;
            }
        }

        return map;
    }

    private bool TrySpawnCryoMember(
        EntProtoId spawnerProto,
        EntityCoordinates coordinates,
        string mission,
        out EntityUid member)
    {
        member = default;

        if (!_prototypes.TryIndex(spawnerProto, out EntityPrototype? proto))
            return false;

        var spawnerName = _factory.GetComponentName<RandomHumanoidSpawnerComponent>();
        if (proto.Components.TryGetValue(spawnerName, out var entry))
        {
            var spawner = (RandomHumanoidSpawnerComponent)entry.Component;
            if (spawner.SettingsPrototypeId is not { } settingsId)
                return false;

            member = _randomHumanoid.SpawnRandomHumanoid(settingsId, coordinates, proto.Name);
        }
        else
        {
            // Прямой спавн сущностей без RandomHumanoidSpawnerComponent (например, борг PlayerBorgChassisERTBattery).
            member = Spawn(spawnerProto, coordinates);
        }

        var target = EnsureComp<ObrMissionTargetComponent>(member);
        target.Mission = mission;
        return true;
    }

    private void PlayTeamStartAudio(ObrTeamPrototype team)
    {
        if (!_prototypes.TryIndex(team.GameRule, out EntityPrototype? ruleProto))
            return;

        var eventName = _factory.GetComponentName<StationEventComponent>();
        if (!ruleProto.Components.TryGetValue(eventName, out var entry))
            return;

        var stationEvent = (StationEventComponent)entry.Component;
        if (stationEvent.StartAudio == null)
            return;

        var filter = Filter.Empty().AddWhere(_gameTicker.UserHasJoinedGame);
        _audio.PlayGlobal(stationEvent.StartAudio, filter, true);
    }
}
