using System.Numerics;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared._Fish.NPC;
using Content.Shared.CombatMode;
using Content.Shared.Mobs;
using Content.Shared.Physics;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    private void ExecuteCoverFire(
        EntityUid uid,
        FishNpcBrainComponent brain,
        TransformComponent xform,
        TimeSpan curTime,
        bool requireLos)
    {
        if (brain.ThreatCoordinates is not { } threat)
            return;

        if (!IsInCover(uid, xform, threat))
        {
            if (TryFindCover(uid, xform, threat, out var cover))
            {
                brain.CoverCoordinates = cover;
                SteerTo(uid, cover);
                Speak(uid, brain, "fish-npc-brain-take-cover");
            }
        }
        else
        {
            _steering.Unregister(uid);
        }

        var canSee = brain.Target != null && HasLos(uid, brain.Target.Value);
        if (requireLos && !canSee)
            return;

        if (brain.Target != null && canSee)
            StartRanged(uid, brain.Target.Value);
        else
            SuppressToward(uid, brain, threat, curTime);
    }

    private void ExecuteCqb(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (brain.Target is not { } target)
            return;

        // CQB: давим короткой дистанцией и продолжаем стрелять, не останавливаясь в открытую.
        SteerTo(uid, new EntityCoordinates(target, Vector2.Zero));
        if (HasLos(uid, target))
            StartRanged(uid, target);
        else if (brain.ThreatCoordinates is { } threat)
            SuppressToward(uid, brain, threat, curTime);
    }

    private void ExecuteCqc(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (brain.Target is not { } target)
            return;

        RemComp<NPCRangedCombatComponent>(uid);
        EnsureComp<NPCMeleeCombatComponent>(uid).Target = target;
        EnableCombat(uid);
        SteerTo(uid, new EntityCoordinates(target, Vector2.Zero));

        if (_melee.TryGetWeapon(uid, out var weaponUid, out var weapon) &&
            weapon.NextAttack <= _timing.CurTime)
        {
            _melee.AttemptLightAttack(uid, weaponUid, weapon, target);
        }
    }

    private void ExecuteRetreat(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform)
    {
        ClearCombat(uid);
        if (brain.ThreatCoordinates is not { } threat)
            return;

        var myPos = _transform.GetWorldPosition(xform);
        var threatPos = _transform.ToMapCoordinates(threat).Position;
        var away = myPos - threatPos;
        if (away.LengthSquared() < 0.01f)
            away = new Vector2(1f, 0f);

        var dest = xform.Coordinates.Offset(away.Normalized() * 8f);
        if (TryFindCover(uid, xform, threat, out var cover))
            dest = cover;

        SteerTo(uid, dest);
    }

    private void ExecuteHold(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (_squads.TryGetValue(brain.SquadId, out var squad) && squad.HoldPoints.Count > 0)
        {
            var hold = squad.HoldPoints[Math.Abs(uid.Id) % squad.HoldPoints.Count];
            SteerTo(uid, hold);
        }

        if (brain.ThreatCoordinates is { } threat)
        {
            if (brain.Target != null && HasLos(uid, brain.Target.Value))
                StartRanged(uid, brain.Target.Value);
            else
                SuppressToward(uid, brain, threat, curTime);
        }
    }

    private void ExecuteReinforce(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (brain.MoveTarget is { } dest)
            SteerTo(uid, dest);
        else if (brain.ThreatCoordinates is { } threat)
            SteerTo(uid, threat);

        if (brain.Target != null && HasLos(uid, brain.Target.Value))
            StartRanged(uid, brain.Target.Value);
    }

    private void MoveToThreatOrTarget(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (brain.Target != null)
            SteerTo(uid, new EntityCoordinates(brain.Target.Value, Vector2.Zero));
        else if (brain.ThreatCoordinates is { } threat)
            SteerTo(uid, threat);
    }

    private void StartRanged(EntityUid uid, EntityUid target)
    {
        RemComp<NPCMeleeCombatComponent>(uid);
        var ranged = EnsureComp<NPCRangedCombatComponent>(uid);
        ranged.Target = target;
        EnableCombat(uid);
    }

    private void SuppressToward(EntityUid uid, FishNpcBrainComponent brain, EntityCoordinates threat, TimeSpan curTime)
    {
        if (curTime < brain.NextShot)
            return;

        if (!_gun.TryGetGun(uid, out var gun))
            return;

        EnableCombat(uid);
        var from = _transform.GetMapCoordinates(uid);
        var to = _transform.ToMapCoordinates(threat);
        if (from.MapId != to.MapId)
            return;

        var dir = to.Position - from.Position;
        if (dir.LengthSquared() < 0.01f)
            dir = new Vector2(1f, 0f);

        // Стреляем в сторону угрозы, даже если стрелка не видно.
        var aim = new MapCoordinates(from.Position + dir.Normalized() * MathF.Min(dir.Length() + 1.5f, 18f), from.MapId);
        var aimCoords = _transform.ToCoordinates(uid, aim);
        if (_gun.AttemptShoot(uid, gun, aimCoords))
            brain.NextShot = curTime + TimeSpan.FromSeconds(MathF.Max(0.12f, 1f / MathF.Max(gun.Comp.FireRateModified, 1f)));
    }

    private bool TryFindCover(EntityUid uid, TransformComponent xform, EntityCoordinates threat, out EntityCoordinates cover)
    {
        cover = xform.Coordinates;
        var threatMap = _transform.ToMapCoordinates(threat);
        var origin = _transform.GetMapCoordinates(xform);
        if (threatMap.MapId != origin.MapId)
            return false;

        var bestScore = float.MinValue;
        var found = false;
        const int samples = 12;
        for (var i = 0; i < samples; i++)
        {
            var angle = MathF.Tau * i / samples;
            for (var radius = 2f; radius <= 6f; radius += 2f)
            {
                var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
                var candidateMap = new MapCoordinates(origin.Position + offset, origin.MapId);
                var candidate = _transform.ToCoordinates(uid, candidateMap);

                // Укрытие: от угрозы точку не видно, а стоять там можно.
                if (_interaction.InRangeUnobstructed(threatMap, candidateMap, range: 40f, collisionMask: CoverMask))
                    continue;

                var distThreat = (candidateMap.Position - threatMap.Position).Length();
                var distSelf = (candidateMap.Position - origin.Position).Length();
                var score = distThreat - distSelf * 0.25f;
                if (score <= bestScore)
                    continue;

                bestScore = score;
                cover = candidate;
                found = true;
            }
        }

        return found;
    }

    private bool IsInCover(EntityUid uid, TransformComponent xform, EntityCoordinates threat)
    {
        var threatMap = _transform.ToMapCoordinates(threat);
        var self = _transform.GetMapCoordinates(xform);
        return !_interaction.InRangeUnobstructed(threatMap, self, range: 40f, collisionMask: CoverMask);
    }

    private void SteerTo(EntityUid uid, EntityCoordinates coordinates)
    {
        var steering = _steering.Register(uid, coordinates);
        steering.Flags |= PathFlags.Climbing | PathFlags.Smashing | PathFlags.Prying | PathFlags.Interact;
    }

    private void EnableTraversal(EntityUid uid)
    {
        if (!TryComp<Content.Server.NPC.HTN.HTNComponent>(uid, out var htn))
            return;

        htn.Blackboard.SetValue(NPCBlackboard.NavClimb, true);
        htn.Blackboard.SetValue(NPCBlackboard.NavSmash, true);
        htn.Blackboard.SetValue(NPCBlackboard.NavPry, true);
        htn.Blackboard.SetValue(NPCBlackboard.NavInteract, true);
    }

    private void EnableCombat(EntityUid uid)
    {
        if (TryComp<CombatModeComponent>(uid, out var combat))
            _combatMode.SetInCombatMode(uid, true, combat);
        else
            EnsureComp<CombatModeComponent>(uid);
    }

    private void ClearCombat(EntityUid uid)
    {
        RemComp<NPCMeleeCombatComponent>(uid);
        RemComp<NPCRangedCombatComponent>(uid);
        if (TryComp<CombatModeComponent>(uid, out var combat))
            _combatMode.SetInCombatMode(uid, false, combat);
    }

    private float GetHealthFraction(EntityUid uid)
    {
        if (!_damageQuery.TryComp(uid, out var damageable))
            return 1f;

        if (!_thresholds.TryGetThresholdForState(uid, MobState.Critical, out var crit) &&
            !_thresholds.TryGetThresholdForState(uid, MobState.Dead, out crit))
            return 1f;

        if (crit <= 0)
            return 1f;

        var total = _damageable.GetPositiveDamage((uid, damageable)).GetTotal();
        return Math.Clamp(1f - (float) (total / crit.Value), 0f, 1f);
    }
}
