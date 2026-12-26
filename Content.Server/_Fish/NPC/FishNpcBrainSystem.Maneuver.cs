using System.Numerics;
using Content.Shared._Fish.NPC;
using Robust.Shared.Map;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    private bool IsNarrowPassage(TransformComponent xform)
    {
        var origin = _transform.GetMapCoordinates(xform);
        var blocked = 0;
        ReadOnlySpan<Vector2> dirs =
        [
            new(1.5f, 0f),
            new(-1.5f, 0f),
            new(0f, 1.5f),
            new(0f, -1.5f),
        ];

        foreach (var dir in dirs)
        {
            var side = new MapCoordinates(origin.Position + dir, origin.MapId);
            if (!_interaction.InRangeUnobstructed(origin, side, range: 2f, collisionMask: CoverMask))
                blocked++;
        }

        return blocked >= 2;
    }

    private bool ShouldFlank(EntityUid uid, FishNpcBrainComponent brain, FishNpcSquad? squad)
    {
        if (squad == null || squad.Members.Count < 3)
            return false;

        if (brain.Doctrine == FishNpcDoctrine.Heavy)
            return false;

        if (brain.FactionStyle == FishNpcFactionStyle.Soviet && squad.Members.Count < 5 && brain.Role != FishNpcSquadRole.Assault)
            return false;

        return brain.Role is FishNpcSquadRole.Rifleman or FishNpcSquadRole.Assault;
    }

    private bool ShouldPeek(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform)
    {
        if (brain.ThreatCoordinates is not { } threat)
            return false;

        if (!xform.Coordinates.TryDistance(EntityManager, threat, out var dist) || dist > 9f)
            return false;

        return brain.Role is FishNpcSquadRole.Assault or FishNpcSquadRole.Rifleman;
    }

    private void ExecuteFlank(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (brain.ThreatCoordinates is not { } threat)
            return;

        if (brain.Target != null && HasLos(uid, brain.Target.Value))
        {
            var dist = GetDistance(uid, brain.Target.Value, xform) ?? 99f;
            if (dist <= brain.CqbRange)
            {
                ExecuteCqb(uid, brain, xform, curTime);
                return;
            }
        }

        var threatMap = _transform.ToMapCoordinates(threat);
        var self = _transform.GetMapCoordinates(xform);
        var dir = threatMap.Position - self.Position;
        if (dir.LengthSquared() < 0.01f)
            dir = new Vector2(1f, 0f);

        dir = dir.Normalized();
        var side = new Vector2(-dir.Y, dir.X) * brain.FlankSide;
        if (!TryFindFlankPoint(uid, self, dir, brain.FlankSide, out var flank))
            flank = self.Position + side * 5f + dir * 2f;

        brain.MoveTarget = AnchorPoint(uid, new MapCoordinates(flank, self.MapId));
        SteerTo(uid, brain.MoveTarget.Value);

        if (brain.Target != null && HasLos(uid, brain.Target.Value))
            TryBurstAt(uid, brain, brain.Target.Value, curTime);
        else
            SuppressToward(uid, brain, threat, curTime);
    }

    private void ExecutePeek(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (brain.ThreatCoordinates is not { } threat)
            return;

        // Выглядываем из укрытия, стреляем и снова прячемся.
        if (brain.Target != null && HasLos(uid, brain.Target.Value))
        {
            TryBurstAt(uid, brain, brain.Target.Value, curTime);
            if (TryFindCover(uid, xform, threat, out var cover))
                SteerTo(uid, cover);
            return;
        }

        var threatMap = _transform.ToMapCoordinates(threat);
        var self = _transform.GetMapCoordinates(xform);
        var dir = threatMap.Position - self.Position;
        if (dir.LengthSquared() < 0.01f)
            dir = new Vector2(0f, 1f);

        var peek = self.Position + dir.Normalized() * 1.6f;
        SteerTo(uid, AnchorPoint(uid, new MapCoordinates(peek, self.MapId)));
        SuppressToward(uid, brain, threat, curTime);
    }

    private bool TryFindFlankPoint(EntityUid uid, MapCoordinates self, Vector2 dir, int sideSign, out Vector2 flank)
    {
        flank = self.Position;
        var side = new Vector2(-dir.Y, dir.X) * sideSign;
        // Ищем точку обхода, до которой можно дойти, а не клетку внутри стены.
        for (var step = 3f; step <= 8f; step += 1.5f)
        {
            var candidates = new[]
            {
                self.Position + side * step,
                self.Position + side * step - dir * 1.5f,
                self.Position + side * (step + 1.5f) + dir * 2f,
            };

            foreach (var candidate in candidates)
            {
                var map = new MapCoordinates(candidate, self.MapId);
                if (!_interaction.InRangeUnobstructed(self, map, range: step + 3f, collisionMask: CoverMask))
                    continue;

                flank = candidate;
                return true;
            }
        }

        return false;
    }

    private bool IsLoneSurvivor(FishNpcBrainComponent brain)
    {
        if (!_squads.TryGetValue(brain.SquadId, out var squad))
            return brain.SquadId != 0;

        return CountAlive(squad) <= 1;
    }

    private EntityCoordinates? FindRegroupPoint(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (!_xformQuery.TryComp(uid, out var xform))
            return null;

        if (!_factionQuery.TryComp(uid, out var faction))
            return null;

        var factionId = GetPrimaryFaction(faction);
        EntityCoordinates? best = null;
        var bestDist = float.MaxValue;
        foreach (var squad in _squads.Values)
        {
            if (squad.Id == brain.SquadId || squad.Faction != factionId || squad.Leader is not { } leader)
                continue;

            if (squad.Members.Count >= squad.PreferredSize)
                continue;

            if (!_xformQuery.TryComp(leader, out var leaderXform) || leaderXform.MapID != xform.MapID)
                continue;

            if (!xform.Coordinates.TryDistance(EntityManager, leaderXform.Coordinates, out var dist) || dist >= bestDist)
                continue;

            bestDist = dist;
            best = AnchorPoint(uid, _transform.GetMapCoordinates(leaderXform));
        }

        return best;
    }

    private void ExecuteRegroup(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform)
    {
        var dest = FindRegroupPoint(uid, brain);
        if (dest == null)
            return;

        brain.MoveTarget = dest;
        SteerTo(uid, dest.Value);
        if (!xform.Coordinates.TryDistance(EntityManager, dest.Value, out var dist) || dist > 2.5f)
            return;

        if (!_factionQuery.TryComp(uid, out var regroupFaction))
            return;

        var other = FindSquadNear(dest.Value, brain.SquadId, GetPrimaryFaction(regroupFaction));
        if (other == null || other.Members.Count >= other.PreferredSize || !_brainQuery.TryComp(uid, out _))
            return;

        LeaveSquad(uid, brain);
        AddMember(other, uid, brain);
        AssignRoles(other);
        Speak(uid, brain, "fish-npc-brain-regroup");
    }
}
