using Content.Shared._Fish.NPC;
using Content.Shared.Mobs;
using Content.Shared.NPC.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    /// <summary>
    /// Диапазон размера отряда растёт вместе с числом NPC одной фракции на карте.
    /// </summary>
    public static void GetSquadSizeRange(int factionCount, int maxCap, out int min, out int max)
    {
        if (factionCount <= 1)
        {
            min = max = Math.Max(factionCount, 1);
            return;
        }

        min = factionCount < 8 ? 2 : 3;
        max = Math.Clamp(2 + factionCount / 3, min, 8);
        if (maxCap > 0)
            max = Math.Min(max, maxCap);

        max = Math.Min(max, factionCount);
        if (min > max)
            min = max;
    }

    public int RollSquadSize(int factionCount, int maxCap)
    {
        GetSquadSizeRange(factionCount, maxCap, out var min, out var max);
        return min >= max ? min : _random.Next(min, max + 1);
    }

    private void RebuildSquads()
    {
        RecountFactions();

        var seen = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<FishNpcBrainComponent, TransformComponent, NpcFactionMemberComponent>();
        while (query.MoveNext(out var uid, out var brain, out var xform, out var faction))
        {
            if (!_mobState.IsAlive(uid) || !seen.Add(uid))
                continue;

            if (brain.SquadId != 0 &&
                _squads.TryGetValue(brain.SquadId, out var existing) &&
                existing.Members.Contains(uid) &&
                existing.MapId == xform.MapID &&
                existing.Faction == GetPrimaryFaction(faction))
                continue;

            if (brain.SquadId != 0)
                LeaveSquad(uid, brain);

            if (brain.SquadId != 0)
                brain.SquadId = 0;

            if (TryJoinNearbySquad(uid, brain, xform, faction))
                continue;

            var factionId = GetPrimaryFaction(faction);
            var factionCount = _factionCounts.GetValueOrDefault((xform.MapID, factionId), 1);
            var preferred = RollSquadSize(factionCount, brain.SquadSize);
            var squad = new FishNpcSquad
            {
                Id = _nextSquadId++,
                Faction = factionId,
                MapId = xform.MapID,
                PreferredSize = preferred,
                InitialSize = preferred,
            };

            AddMember(squad, uid, brain);
            _nearby.Clear();
            var gatherRadius = brain.SquadRadius + preferred * 0.4f;
            _lookup.GetEntitiesInRange(xform.Coordinates, gatherRadius, _nearby);
            foreach (var other in _nearby)
            {
                if (squad.Members.Count >= squad.PreferredSize)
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
            squad.InitialSize = squad.Members.Count;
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

    private void RecountFactions()
    {
        _factionCounts.Clear();
        var query = EntityQueryEnumerator<FishNpcBrainComponent, TransformComponent, NpcFactionMemberComponent>();
        while (query.MoveNext(out var uid, out _, out var xform, out var faction))
        {
            if (!_mobState.IsAlive(uid))
                continue;

            var key = (xform.MapID, GetPrimaryFaction(faction));
            _factionCounts[key] = _factionCounts.GetValueOrDefault(key) + 1;
        }
    }

    private void UpdateSquadOrders(TimeSpan curTime)
    {
        foreach (var squad in _squads.Values)
        {
            RefreshSquadThreat(squad);
            squad.BoundPhase = ((int) curTime.TotalSeconds / 1) % 2 == 0;
            squad.CoveringWounded = false;

            var alive = CountAlive(squad);
            if (alive < squad.Members.Count)
                squad.Casualties = true;

            foreach (var member in squad.Members)
            {
                if (_brainQuery.TryComp(member, out var brain) && brain.Mode == FishNpcMode.RetreatRegen)
                    squad.CoveringWounded = true;
            }

            EnsureCommander(squad);
            AssignRoles(squad);
            AssignFocusTarget(squad);
            UpdateRetreat(squad, alive);

            if (squad.Casualties && squad.Messenger == null && alive >= 2)
                DispatchMessenger(squad);

            if (squad.Alerted)
                AssignHoldPoints(squad);
        }
    }

    private void AssignFocusTarget(FishNpcSquad squad)
    {
        EntityUid? focus = null;
        var best = float.MinValue;
        foreach (var member in squad.Members)
        {
            if (!_brainQuery.TryComp(member, out var brain) || brain.Target is not { } target)
                continue;

            if (!_mobState.IsAlive(member) || !_xformQuery.TryComp(member, out var xform))
                continue;

            var score = ScoreTarget(member, brain, xform, target);
            if (score <= best)
                continue;

            best = score;
            focus = target;
        }

        if (focus != null && (!Exists(focus.Value) || !IsAliveCombatant(focus.Value)))
            focus = null;

        squad.FocusTarget = focus;
    }

    private void UpdateRetreat(FishNpcSquad squad, int alive)
    {
        var start = Math.Max(squad.InitialSize, squad.Members.Count);
        var losing = start >= 2 && alive * 2 < start;
        squad.Retreating = losing && squad.Alerted && !HasNearbyHelp(squad);
    }

    private bool HasNearbyHelp(FishNpcSquad squad)
    {
        if (squad.Leader is not { } leader || !_xformQuery.TryComp(leader, out var leaderXform))
            return false;

        foreach (var other in _squads.Values)
        {
            if (other.Id == squad.Id || other.Faction != squad.Faction || other.Leader is not { } otherLeader)
                continue;

            if (!_xformQuery.TryComp(otherLeader, out var otherXform) || otherXform.MapID != leaderXform.MapID)
                continue;

            if (leaderXform.Coordinates.TryDistance(EntityManager, otherXform.Coordinates, out var dist) && dist <= 20f)
                return true;
        }

        return false;
    }

    private void EnsureCommander(FishNpcSquad squad)
    {
        if (squad.Leader is { } leader && _mobState.IsAlive(leader) && squad.Members.Contains(leader))
            return;

        EntityUid? next = null;
        var best = -1f;
        foreach (var member in squad.Members)
        {
            if (!_mobState.IsAlive(member) || !_brainQuery.TryComp(member, out var brain))
                continue;

            if (brain.Role == FishNpcSquadRole.Messenger || brain.Doctrine == FishNpcDoctrine.Heavy)
                continue;

            var health = GetHealthFraction(member);
            if (health <= best)
                continue;

            best = health;
            next = member;
        }

        next ??= squad.Members.Count > 0 ? squad.Members[0] : null;
        if (next == null || !_brainQuery.TryComp(next.Value, out var nextBrain))
            return;

        squad.Leader = next;
        SetRole(next.Value, nextBrain, FishNpcSquadRole.Leader);
        Speak(next.Value, nextBrain, "fish-npc-brain-new-leader");
    }

    private void DispatchMessenger(FishNpcSquad squad)
    {
        EntityUid? runner = null;
        var bestHealth = -1f;
        foreach (var member in squad.Members)
        {
            if (!_brainQuery.TryComp(member, out var brain) || !_mobState.IsAlive(member))
                continue;

            if (brain.Role is FishNpcSquadRole.Rear or FishNpcSquadRole.Medic or FishNpcSquadRole.Leader)
                continue;

            if (brain.Doctrine == FishNpcDoctrine.Heavy)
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
        SetRole(runner.Value, runnerBrain, FishNpcSquadRole.Messenger);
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
                squad.Messenger = null;
                SetRole(uid, brain, FishNpcSquadRole.Rifleman);
                SetMode(uid, brain, FishNpcMode.Search);
                return;
            }

            dest = brain.MoveTarget.Value;
        }

        SteerTo(uid, dest);
        if (!xform.Coordinates.TryDistance(EntityManager, dest, out var dist) || dist > 2.2f)
            return;

        // Дошёл до чужого отряда: передаёт угрозу и идёт дальше собирать группы.
        var other = FindSquadNear(dest, squad.Id, squad.Faction);
        if (other != null)
        {
            other.Alerted = true;
            other.ThreatCoordinates = squad.ThreatCoordinates;
            other.ThreatEntity = squad.ThreatEntity;
            other.ThreatMemoryUntil = squad.ThreatMemoryUntil;
            squad.ContactedSquads.Add(other.Id);
            AssignHoldPoints(other);
            Speak(uid, brain, "fish-npc-brain-report");

            foreach (var member in other.Members)
            {
                if (!_brainQuery.TryComp(member, out var otherBrain) || !_mobState.IsAlive(member))
                    continue;

                // Не все бегут в одну точку: часть держит проходы.
                if (otherBrain.Role is FishNpcSquadRole.Support or FishNpcSquadRole.Rear or FishNpcSquadRole.Medic or FishNpcSquadRole.Leader)
                    IssueOrder(member, otherBrain, FishNpcMode.HoldChoke);
                else
                {
                    otherBrain.MoveTarget = squad.ThreatCoordinates;
                    IssueOrder(member, otherBrain, FishNpcMode.Reinforce);
                }

                Speak(member, otherBrain, "fish-npc-brain-warned");
            }
        }

        brain.MoveTarget = FindOtherSquadPoint(squad, uid);
        if (brain.MoveTarget == null)
        {
            squad.Messenger = null;
            SetRole(uid, brain, FishNpcSquadRole.Rifleman);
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
            best = AnchorPoint(runner, _transform.GetMapCoordinates(leaderXform));
        }

        return best;
    }

    private FishNpcSquad? FindSquadNear(EntityCoordinates coords, int ignoreId, string faction)
    {
        foreach (var squad in _squads.Values)
        {
            if (squad.Id == ignoreId || squad.Faction != faction || squad.Leader is not { } leader)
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
        squad.HoldPoints.Add(AnchorPoint(leader, new MapCoordinates(self.Position + side * 2f, self.MapId)));
        squad.HoldPoints.Add(AnchorPoint(leader, new MapCoordinates(self.Position - side * 2f, self.MapId)));
        squad.HoldPoints.Add(AnchorPoint(leader, new MapCoordinates(self.Position + dir * 1.5f, self.MapId)));
    }

    private void RefreshSquadThreat(FishNpcSquad squad)
    {
        var now = _timing.CurTime;
        if (squad.ThreatCoordinates != null && squad.ThreatMemoryUntil != default && now >= squad.ThreatMemoryUntil)
        {
            squad.ThreatCoordinates = null;
            squad.ThreatEntity = null;
        }

        foreach (var member in squad.Members)
        {
            if (!_brainQuery.TryComp(member, out var brain) || brain.ThreatCoordinates is not { } threat)
                continue;

            if (brain.ThreatMemoryUntil < squad.ThreatMemoryUntil && squad.ThreatCoordinates != null)
                continue;

            squad.ThreatCoordinates = threat;
            squad.ThreatEntity = brain.Target ?? brain.LastAttacker;
            squad.ThreatMemoryUntil = brain.ThreatMemoryUntil > now ? brain.ThreatMemoryUntil : squad.ThreatMemoryUntil;
            squad.Alerted = true;
        }

        if (squad.ThreatCoordinates is not { } shared || now >= squad.ThreatMemoryUntil)
            return;

        // Услышанная угроза расходится по отряду, даже если видел её только один боец.
        foreach (var member in squad.Members)
        {
            if (!_brainQuery.TryComp(member, out var brain) || brain.ThreatCoordinates != null)
                continue;

            brain.ThreatCoordinates = shared;
            brain.ThreatMemoryUntil = squad.ThreatMemoryUntil;
        }
    }

    private void AddMember(FishNpcSquad squad, EntityUid uid, FishNpcBrainComponent brain)
    {
        brain.SquadId = squad.Id;
        brain.FlankSide = squad.Members.Count % 2 == 0 ? 1 : -1;
        squad.Members.Add(uid);
    }

    private void AssignRoles(FishNpcSquad squad)
    {
        EntityUid? support = null;
        var bestFireRate = -1f;
        foreach (var member in squad.Members)
        {
            if (!_gun.TryGetGun(member, out var gun))
                continue;

            if (gun.Comp.FireRateModified <= bestFireRate)
                continue;

            bestFireRate = gun.Comp.FireRateModified;
            support = member;
        }

        var leader = squad.Leader is { } current && squad.Members.Contains(current) && _mobState.IsAlive(current)
            ? current
            : squad.Members[0];

        var assaultAssigned = false;
        foreach (var member in squad.Members)
        {
            if (!_brainQuery.TryComp(member, out var brain))
                continue;

            if (brain.Role == FishNpcSquadRole.Messenger)
                continue;

            if (member == leader)
                SetRole(member, brain, FishNpcSquadRole.Leader);
            else if (LooksLikeMedic(member))
                SetRole(member, brain, FishNpcSquadRole.Medic);
            else if (member == support)
                SetRole(member, brain, FishNpcSquadRole.Support);
            else if (!assaultAssigned)
            {
                SetRole(member, brain, FishNpcSquadRole.Assault);
                assaultAssigned = true;
            }
            else
                SetRole(member, brain, FishNpcSquadRole.Rifleman);
        }

        squad.Leader = leader;
    }

    private void IssueOrder(EntityUid uid, FishNpcBrainComponent brain, FishNpcMode mode)
    {
        brain.OrderedMode = mode;
        brain.OrderUntil = _timing.CurTime + TimeSpan.FromSeconds(12);
        SetMode(uid, brain, mode);
    }

    private bool TryJoinNearbySquad(
        EntityUid uid,
        FishNpcBrainComponent brain,
        TransformComponent xform,
        NpcFactionMemberComponent faction)
    {
        var factionId = GetPrimaryFaction(faction);
        foreach (var squad in _squads.Values)
        {
            if (squad.Faction != factionId || squad.MapId != xform.MapID || squad.Members.Count >= squad.PreferredSize)
                continue;

            if (squad.Leader is not { } leader || !_xformQuery.TryComp(leader, out var leaderXform))
                continue;

            if (!xform.Coordinates.TryDistance(EntityManager, leaderXform.Coordinates, out var dist) || dist > brain.SquadRadius)
                continue;

            AddMember(squad, uid, brain);
            AssignRoles(squad);
            return true;
        }

        return false;
    }

    private void LeaveSquad(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (!_squads.TryGetValue(brain.SquadId, out var squad))
        {
            brain.SquadId = 0;
            return;
        }

        squad.Members.Remove(uid);
        brain.SquadId = 0;
        if (squad.Leader == uid)
            squad.Leader = null;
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
            for (var i = squad.Members.Count - 1; i >= 0; i--)
            {
                var member = squad.Members[i];
                if (Exists(member) && _mobState.IsAlive(member))
                    continue;

                squad.Members.RemoveAt(i);
                if (_brainQuery.TryComp(member, out var deadBrain) && deadBrain.SquadId == squad.Id)
                    deadBrain.SquadId = 0;
            }
            if (squad.Members.Count == 0)
                dead.Add(squad.Id);
            else
                EnsureCommander(squad);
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
