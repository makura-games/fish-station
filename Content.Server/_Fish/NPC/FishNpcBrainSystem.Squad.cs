using Content.Shared._Fish.NPC;
using Content.Shared.Mobs;
using Content.Shared.NPC.Components;
using Robust.Shared.Map;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    private void RebuildSquads()
    {
        var seen = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<FishNpcBrainComponent, TransformComponent, NpcFactionMemberComponent>();
        while (query.MoveNext(out var uid, out var brain, out var xform, out var faction))
        {
            if (!_mobState.IsAlive(uid) || !seen.Add(uid))
                continue;

            if (brain.SquadId != 0 && _squads.ContainsKey(brain.SquadId))
                continue;

            var factionId = GetPrimaryFaction(faction);
            var squad = new FishNpcSquad
            {
                Id = _nextSquadId++,
                Faction = factionId,
            };

            AddMember(squad, uid, brain);
            _nearby.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, brain.SquadRadius, _nearby);
            foreach (var other in _nearby)
            {
                if (squad.Members.Count >= brain.SquadSize)
                    break;

                if (other == uid || !seen.Add(other))
                    continue;

                if (!_brainQuery.TryComp(other, out var otherBrain) || otherBrain.SquadId != 0)
                    continue;

                if (!_factionQuery.TryComp(other, out var otherFaction) || GetPrimaryFaction(otherFaction) != factionId)
                    continue;

                if (!_mobState.IsAlive(other))
                    continue;

                AddMember(squad, other, otherBrain);
            }

            AssignRoles(squad);
            _squads[squad.Id] = squad;

            foreach (var member in squad.Members)
            {
                if (_brainQuery.TryComp(member, out var memberBrain) && !memberBrain.AnnouncedSquad)
                {
                    memberBrain.AnnouncedSquad = true;
                    Speak(member, memberBrain, "fish-npc-brain-form-squad");
                }
            }
        }

        PruneSquads();
    }

    private void UpdateSquadOrders(TimeSpan curTime)
    {
        foreach (var squad in _squads.Values)
        {
            RefreshSquadThreat(squad);
            var alive = CountAlive(squad);
            if (alive < squad.Members.Count)
                squad.Casualties = true;

            if (squad.Casualties && squad.Messenger == null && alive >= 2)
                DispatchMessenger(squad);

            if (squad.Alerted)
                AssignHoldPoints(squad);
        }
    }

    private void DispatchMessenger(FishNpcSquad squad)
    {
        EntityUid? runner = null;
        var bestHealth = -1f;
        foreach (var member in squad.Members)
        {
            if (!_brainQuery.TryComp(member, out var brain) || !_mobState.IsAlive(member))
                continue;

            if (brain.Role == FishNpcSquadRole.Rear)
                continue;

            var health = GetHealthFraction(member);
            if (health <= bestHealth)
                continue;

            bestHealth = health;
            runner = member;
        }

        if (runner == null || !_brainQuery.TryComp(runner.Value, out var runnerBrain))
            return;

        squad.Messenger = runner;
        runnerBrain.Role = FishNpcSquadRole.Messenger;
        runnerBrain.MoveTarget = FindOtherSquadPoint(squad, runner.Value);
        SetMode(runner.Value, runnerBrain, FishNpcMode.Messenger);
        Speak(runner.Value, runnerBrain, "fish-npc-brain-messenger");
    }

    private void ExecuteMessenger(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform)
    {
        if (!_squads.TryGetValue(brain.SquadId, out var squad))
            return;

        if (brain.MoveTarget is not { } dest)
        {
            brain.MoveTarget = FindOtherSquadPoint(squad, uid);
            if (brain.MoveTarget == null)
            {
                brain.Role = FishNpcSquadRole.Rifleman;
                SetMode(uid, brain, FishNpcMode.Search);
                return;
            }

            dest = brain.MoveTarget.Value;
        }

        SteerTo(uid, dest);
        if (!xform.Coordinates.TryDistance(EntityManager, dest, out var dist) || dist > 2.2f)
            return;

        // Дошёл до чужого отряда: передаёт угрозу и идёт дальше собирать группы.
        var other = FindSquadNear(dest, squad.Id);
        if (other != null)
        {
            other.Alerted = true;
            other.ThreatCoordinates = squad.ThreatCoordinates;
            other.ThreatEntity = squad.ThreatEntity;
            squad.ContactedSquads.Add(other.Id);
            AssignHoldPoints(other);
            Speak(uid, brain, "fish-npc-brain-report");

            foreach (var member in other.Members)
            {
                if (!_brainQuery.TryComp(member, out var otherBrain) || !_mobState.IsAlive(member))
                    continue;

                // Не все бегут в одну точку: часть держит проходы.
                if (otherBrain.Role == FishNpcSquadRole.Support || otherBrain.Role == FishNpcSquadRole.Rear)
                    SetMode(member, otherBrain, FishNpcMode.HoldChoke);
                else
                {
                    otherBrain.MoveTarget = squad.ThreatCoordinates;
                    SetMode(member, otherBrain, FishNpcMode.Reinforce);
                }

                Speak(member, otherBrain, "fish-npc-brain-warned");
            }
        }

        brain.MoveTarget = FindOtherSquadPoint(squad, uid);
        if (brain.MoveTarget == null)
        {
            squad.Messenger = null;
            brain.Role = FishNpcSquadRole.Rifleman;
            SetMode(uid, brain, FishNpcMode.Search);
            Speak(uid, brain, "fish-npc-brain-return");
        }
        else
        {
            Speak(uid, brain, "fish-npc-brain-continue-relay");
        }
    }

    private EntityCoordinates? FindOtherSquadPoint(FishNpcSquad squad, EntityUid runner)
    {
        EntityCoordinates? best = null;
        var bestDist = float.MaxValue;
        if (!_xformQuery.TryComp(runner, out var runnerXform))
            return null;

        foreach (var other in _squads.Values)
        {
            if (other.Id == squad.Id || other.Faction != squad.Faction || squad.ContactedSquads.Contains(other.Id))
                continue;

            if (other.Leader is not { } leader || !_xformQuery.TryComp(leader, out var leaderXform))
                continue;

            if (leaderXform.MapID != runnerXform.MapID)
                continue;

            if (!runnerXform.Coordinates.TryDistance(EntityManager, leaderXform.Coordinates, out var dist))
                continue;

            if (dist >= bestDist)
                continue;

            bestDist = dist;
            best = leaderXform.Coordinates;
        }

        return best;
    }

    private FishNpcSquad? FindSquadNear(EntityCoordinates coords, int ignoreId)
    {
        foreach (var squad in _squads.Values)
        {
            if (squad.Id == ignoreId || squad.Leader is not { } leader)
                continue;

            if (!_xformQuery.TryComp(leader, out var leaderXform))
                continue;

            if (leaderXform.Coordinates.TryDistance(EntityManager, coords, out var dist) && dist <= 4f)
                return squad;
        }

        return null;
    }

    private void AssignHoldPoints(FishNpcSquad squad)
    {
        squad.HoldPoints.Clear();
        if (squad.ThreatCoordinates is not { } threat || squad.Leader is not { } leader)
            return;

        if (!_xformQuery.TryComp(leader, out var leaderXform))
            return;

        // Точки удержания смещены от угрозы, чтобы отряд контролировал проход, а не толпился.
        var threatPos = _transform.ToMapCoordinates(threat);
        var self = _transform.GetMapCoordinates(leaderXform);
        var dir = self.Position - threatPos.Position;
        if (dir.LengthSquared() < 0.01f)
            dir = new System.Numerics.Vector2(0f, 1f);

        dir = dir.Normalized();
        var side = new System.Numerics.Vector2(-dir.Y, dir.X);
        squad.HoldPoints.Add(_transform.ToCoordinates(leader, new MapCoordinates(self.Position + side * 2f, self.MapId)));
        squad.HoldPoints.Add(_transform.ToCoordinates(leader, new MapCoordinates(self.Position - side * 2f, self.MapId)));
        squad.HoldPoints.Add(_transform.ToCoordinates(leader, new MapCoordinates(self.Position + dir * 1.5f, self.MapId)));
    }

    private void RefreshSquadThreat(FishNpcSquad squad)
    {
        foreach (var member in squad.Members)
        {
            if (!_brainQuery.TryComp(member, out var brain))
                continue;

            if (brain.ThreatCoordinates != null)
            {
                squad.ThreatCoordinates = brain.ThreatCoordinates;
                squad.ThreatEntity = brain.Target ?? brain.LastAttacker;
                squad.Alerted = true;
            }
        }
    }

    private void AddMember(FishNpcSquad squad, EntityUid uid, FishNpcBrainComponent brain)
    {
        brain.SquadId = squad.Id;
        squad.Members.Add(uid);
    }

    private void AssignRoles(FishNpcSquad squad)
    {
        for (var i = 0; i < squad.Members.Count; i++)
        {
            if (!_brainQuery.TryComp(squad.Members[i], out var brain))
                continue;

            brain.Role = i switch
            {
                0 => FishNpcSquadRole.Leader,
                1 => FishNpcSquadRole.Support,
                _ => FishNpcSquadRole.Rifleman,
            };

            if (brain.Role == FishNpcSquadRole.Leader)
                squad.Leader = squad.Members[i];
        }
    }

    private void LeaveSquad(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (!_squads.TryGetValue(brain.SquadId, out var squad))
            return;

        squad.Members.Remove(uid);
        if (squad.Leader == uid)
            squad.Leader = squad.Members.Count > 0 ? squad.Members[0] : null;
        if (squad.Messenger == uid)
            squad.Messenger = null;
        if (squad.Members.Count == 0)
            _squads.Remove(squad.Id);
        else
            squad.Casualties = true;
    }

    private void PruneSquads()
    {
        var dead = new List<int>();
        foreach (var squad in _squads.Values)
        {
            squad.Members.RemoveAll(member => !Exists(member) || !_mobState.IsAlive(member));
            if (squad.Members.Count == 0)
                dead.Add(squad.Id);
        }

        foreach (var id in dead)
            _squads.Remove(id);
    }

    private int CountAlive(FishNpcSquad squad)
    {
        var count = 0;
        foreach (var member in squad.Members)
        {
            if (_mobState.IsAlive(member))
                count++;
        }

        return count;
    }

    private static string GetPrimaryFaction(NpcFactionMemberComponent faction)
    {
        foreach (var id in faction.Factions)
            return id;

        return string.Empty;
    }
}
