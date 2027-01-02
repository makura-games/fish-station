using System.Numerics;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared._Fish.NPC;
using Content.Shared.CombatMode;
using Content.Shared.Mobs;
using Content.Shared.Physics;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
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

        if (brain.Doctrine == FishNpcDoctrine.Heavy && brain.Target != null)
        {
            var dist = GetDistance(uid, brain.Target.Value, xform) ?? 99f;
            if (dist < 4.5f)
            {
                var myPos = _transform.GetWorldPosition(xform);
                var threatPos = _transform.ToMapCoordinates(threat).Position;
                var away = myPos - threatPos;
                if (away.LengthSquared() < 0.01f)
                    away = new Vector2(1f, 0f);
                var backed = new MapCoordinates(myPos + away.Normalized() * 4f, xform.MapID);
                SteerTo(uid, AnchorPoint(uid, backed));
                if (HasLos(uid, brain.Target.Value))
                    TryBurstAt(uid, brain, brain.Target.Value, curTime);
                return;
            }
        }

        if (brain.FactionStyle == FishNpcFactionStyle.Silicon && GetHealthFraction(uid) > 0.5f)
        {
            // Синтетики хуже прячутся и дольше держат контакт.
        }
        else if (!IsInCover(uid, xform, threat))
        {
            if (TryFindCover(uid, xform, threat, out var cover))
            {
                brain.CoverCoordinates = cover;
                SteerTo(uid, cover);
                Speak(uid, brain, "fish-npc-brain-take-cover");
            }
        }
        else if (!ShouldBound(uid, brain))
        {
            _steering.Unregister(uid);
        }
        else if (TryFindCover(uid, xform, threat, out var nextCover))
        {
            // Перебежка: пока напарник держит огонь, боец меняет укрытие.
            brain.CoverCoordinates = nextCover;
            SteerTo(uid, nextCover);
            Speak(uid, brain, "fish-npc-brain-bound");
        }

        if (ShouldBound(uid, brain) && !IsOverwatch(uid, brain))
            return;

        var canSee = brain.Target != null && HasLos(uid, brain.Target.Value);
        if (brain.Target != null && TargetInSmoke(uid, brain, brain.Target.Value))
        {
            // В дыму не стреляем вслепую, а обходим облако.
            ExecuteFlank(uid, brain, xform, curTime);
            return;
        }

        if (requireLos && !canSee)
            return;

        if (brain.Target != null && canSee)
            TryBurstAt(uid, brain, brain.Target.Value, curTime);
        else
            SuppressToward(uid, brain, threat, curTime);
    }

    private void ExecuteCqb(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (brain.Target is not { } target)
            return;

        TryThrowGrenade(uid, brain, preferSmoke: !HasLos(uid, target), curTime);

        // CQB: давим короткой дистанцией и продолжаем стрелять очередями.
        SteerTo(uid, new EntityCoordinates(target, Vector2.Zero));
        if (HasLos(uid, target))
            TryBurstAt(uid, brain, target, curTime);
        else if (brain.ThreatCoordinates is { } threat)
            SuppressToward(uid, brain, threat, curTime);
    }

    private void ExecuteCqc(EntityUid uid, FishNpcBrainComponent brain, TimeSpan curTime)
    {
        if (brain.Target is not { } target)
            return;

        EnableCombat(uid);
        SteerTo(uid, new EntityCoordinates(target, Vector2.Zero));

        // Сначала выстрел в упор, затем мили.
        if (HasLos(uid, target) && GetAmmoCount(uid) > 0)
            TryBurstAt(uid, brain, target, curTime);

        if (TryGetCombatWeapon(uid, out var weaponUid, out var weapon) &&
            weapon.NextAttack <= _timing.CurTime)
        {
            _melee.AttemptLightAttack(uid, weaponUid, weapon, target);
        }
    }

    private void ExecuteRetreat(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (brain.ThreatCoordinates is not { } threat)
            return;

        // Тяжёлый корпус отходит на рабочую дистанцию и продолжает стрелять.
        if (brain.Doctrine == FishNpcDoctrine.Heavy && brain.Target != null && HasLos(uid, brain.Target.Value))
        {
            var myPos = _transform.GetWorldPosition(xform);
            var threatPos = _transform.ToMapCoordinates(threat).Position;
            var away = myPos - threatPos;
            if (away.LengthSquared() < 0.01f)
                away = new Vector2(1f, 0f);

            var backed = new MapCoordinates(myPos + away.Normalized() * 4f, xform.MapID);
            SteerTo(uid, AnchorPoint(uid, backed));
            TryBurstAt(uid, brain, brain.Target.Value, curTime);
            return;
        }

        ClearCombat(uid);
        var self = _transform.GetWorldPosition(xform);
        var threatMap = _transform.ToMapCoordinates(threat).Position;
        var delta = self - threatMap;
        if (delta.LengthSquared() < 0.01f)
            delta = new Vector2(1f, 0f);

        var dest = AnchorPoint(uid, new MapCoordinates(self + delta.Normalized() * 8f, xform.MapID));
        if (TryFindCover(uid, xform, threat, out var cover))
            dest = cover;

        SteerTo(uid, dest);
    }

    private void ExecuteHold(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (_squads.TryGetValue(brain.SquadId, out var squad) && squad.HoldPoints.Count > 0)
        {
            var hold = squad.HoldPoints[Math.Abs(uid.Id) % squad.HoldPoints.Count];
            // На достигнутой точке снимаем steering, иначе щит так и не поднимается.
            if (xform.Coordinates.TryDistance(EntityManager, hold, out var holdDist) && holdDist <= 1.2f)
                _steering.Unregister(uid);
            else
                SteerTo(uid, hold);
        }

        if (brain.ThreatCoordinates is not { } threat)
            return;

        if (brain.Target != null && HasLos(uid, brain.Target.Value))
            TryBurstAt(uid, brain, brain.Target.Value, curTime);
        else
            SuppressToward(uid, brain, threat, curTime);
    }

    private void ExecuteReinforce(EntityUid uid, FishNpcBrainComponent brain, TimeSpan curTime)
    {
        if (brain.MoveTarget is { } dest)
            SteerTo(uid, dest);
        else if (brain.ThreatCoordinates is { } threat)
            SteerTo(uid, threat);

        if (brain.Target != null && HasLos(uid, brain.Target.Value))
            TryBurstAt(uid, brain, brain.Target.Value, curTime);
    }

    private void MoveToThreatOrTarget(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (brain.Target != null)
            SteerTo(uid, new EntityCoordinates(brain.Target.Value, Vector2.Zero));
        else if (brain.ThreatCoordinates is { } threat)
            SteerTo(uid, threat);
    }

    private void TryBurstAt(EntityUid uid, FishNpcBrainComponent brain, EntityUid target, TimeSpan curTime)
    {
        if (curTime < brain.NextShot)
            return;

        if (!_gun.TryGetGun(uid, out var gun))
            return;

        if (GetAmmoCount(uid) <= 0)
            return;

        if (!BeginBurstWindow(brain, curTime, gun.Comp.FireRateModified))
            return;

        EnableCombat(uid);
        RemComp<NPCRangedCombatComponent>(uid);
        RemComp<NPCMeleeCombatComponent>(uid);

        if (!_xformQuery.TryComp(target, out var targetXform))
            return;

        if (_gun.AttemptShoot(uid, gun, targetXform.Coordinates, target))
        {
            brain.BurstRemaining--;
            brain.NextShot = curTime + TimeSpan.FromSeconds(MathF.Max(0.08f, 1f / MathF.Max(gun.Comp.FireRateModified, 1f)));
        }
    }

    private void SuppressToward(EntityUid uid, FishNpcBrainComponent brain, EntityCoordinates threat, TimeSpan curTime)
    {
        if (curTime < brain.NextShot)
            return;

        if (!_gun.TryGetGun(uid, out var gun) || GetAmmoCount(uid) <= 0)
            return;

        if (!BeginBurstWindow(brain, curTime, gun.Comp.FireRateModified))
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
        {
            brain.BurstRemaining--;
            brain.NextShot = curTime + TimeSpan.FromSeconds(MathF.Max(0.12f, 1f / MathF.Max(gun.Comp.FireRateModified, 1f)));
        }
    }

    private bool BeginBurstWindow(FishNpcBrainComponent brain, TimeSpan curTime, float fireRate)
    {
        if (brain.BurstRemaining > 0)
            return true;

        // Пауза между очередями, чтобы огонь не был сплошным автоматом.
        brain.BurstRemaining = _random.Next(2, 5);
        brain.NextShot = curTime + TimeSpan.FromSeconds(_random.NextFloat(0.45f, 0.9f));
        return false;
    }

    private int GetAmmoCount(EntityUid uid)
    {
        if (!_gun.TryGetGun(uid, out var gun))
            return 0;

        if (!HasAmmoProvider(gun))
            return 1;

        var ammoEv = new GetAmmoCountEvent();
        RaiseLocalEvent(gun, ref ammoEv);
        return ammoEv.Count;
    }

    private bool NeedsReload(EntityUid uid)
    {
        if (!_gun.TryGetGun(uid, out var gun))
            return TryFindLoadedGun(uid, out _);

        // Ствол без счётчика патронов и гранатомётный заряд не запирают NPC в режиме перезарядки.
        if (!HasAmmoProvider(gun) || IsSpecialPayloadGun(gun))
            return false;

        return GetAmmoCount(uid) <= 0;
    }

    private bool HasAmmoProvider(EntityUid gun)
    {
        return HasComp<BasicEntityAmmoProviderComponent>(gun) ||
               HasComp<BatteryAmmoProviderComponent>(gun) ||
               HasComp<BallisticAmmoProviderComponent>(gun) ||
               HasComp<MagazineAmmoProviderComponent>(gun) ||
               HasComp<ChamberMagazineAmmoProviderComponent>(gun);
    }

    private bool IsSpecialPayloadGun(EntityUid gun)
    {
        if (!TryComp<BasicEntityAmmoProviderComponent>(gun, out var ammo))
            return false;

        var proto = ammo.Proto.Id;
        return proto.Contains("Grenade", StringComparison.OrdinalIgnoreCase) ||
               proto.Contains("TearGas", StringComparison.OrdinalIgnoreCase) ||
               proto.Contains("Smoke", StringComparison.OrdinalIgnoreCase) ||
               proto.Contains("Stinger", StringComparison.OrdinalIgnoreCase) ||
               proto.Contains("EMP", StringComparison.OrdinalIgnoreCase) ||
               proto.Contains("Bola", StringComparison.OrdinalIgnoreCase) ||
               proto.Contains("Flash", StringComparison.OrdinalIgnoreCase);
    }

    private bool ShouldBound(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (!_squads.TryGetValue(brain.SquadId, out var squad) || squad.Members.Count < 2)
            return false;

        return brain.Role is FishNpcSquadRole.Rifleman or FishNpcSquadRole.Assault;
    }

    private bool IsOverwatch(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (!_squads.TryGetValue(brain.SquadId, out var squad))
            return true;

        if (brain.Role is FishNpcSquadRole.Leader or FishNpcSquadRole.Support)
            return true;

        var index = squad.Members.IndexOf(uid);
        if (index < 0)
            return true;

        return squad.BoundPhase == (index % 2 == 0);
    }

    private bool TryFindCover(EntityUid uid, TransformComponent xform, EntityCoordinates threat, out EntityCoordinates cover)
    {
        if (_brainQuery.TryComp(uid, out var brain) &&
            brain.CachedCoverSearchThreat == threat &&
            _timing.CurTime < brain.NextCoverSearch)
        {
            cover = brain.CachedCoverFound ? brain.CachedCover : xform.Coordinates;
            return brain.CachedCoverFound;
        }

        var found = FindCoverUncached(uid, xform, threat, out cover);
        if (brain != null)
        {
            brain.CachedCoverSearchThreat = threat;
            brain.CachedCoverFound = found;
            brain.CachedCover = cover;
            brain.NextCoverSearch = _timing.CurTime + TimeSpan.FromSeconds(ThinkInterval);
        }

        return found;
    }

    private bool FindCoverUncached(EntityUid uid, TransformComponent xform, EntityCoordinates threat, out EntityCoordinates cover)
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
                var candidate = AnchorPoint(uid, candidateMap);

                // Укрытие: от угрозы точку не видно, а стоять там можно.
                if (_interaction.InRangeUnobstructed(threatMap, candidateMap, range: 40f, collisionMask: CoverMask))
                    continue;

                if (!CanStandAt(candidateMap))
                    continue;

                // Точка должна быть достижима по прямой от бойца, а не сидеть за стеной.
                if (!_interaction.InRangeUnobstructed(origin, candidateMap, range: radius + 1.5f, collisionMask: CollisionGroup.Impassable))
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
        if (_brainQuery.TryComp(uid, out var brain) &&
            brain.CachedCoverCheckThreat == threat &&
            _timing.CurTime < brain.NextCoverCheck)
        {
            return brain.CachedInCover;
        }

        var threatMap = _transform.ToMapCoordinates(threat);
        var self = _transform.GetMapCoordinates(xform);
        var covered = !_interaction.InRangeUnobstructed(threatMap, self, range: 40f, collisionMask: CoverMask);
        if (brain != null)
        {
            brain.CachedCoverCheckThreat = threat;
            brain.CachedInCover = covered;
            brain.NextCoverCheck = _timing.CurTime + TimeSpan.FromSeconds(ThinkInterval);
        }

        return covered;
    }

    private void SteerTo(EntityUid uid, EntityCoordinates coordinates)
    {
        if (TryComp<NPCSteeringComponent>(uid, out var current) && current.Coordinates.Equals(coordinates))
        {
            current.Flags |= PathFlags.Climbing | PathFlags.Smashing | PathFlags.Prying | PathFlags.Interact;
            return;
        }

        LowerShields(uid);
        var steering = _steering.Register(uid, coordinates);
        steering.Flags |= PathFlags.Climbing | PathFlags.Smashing | PathFlags.Prying | PathFlags.Interact;
    }

    private bool CanStandAt(MapCoordinates coords)
    {
        var bounds = Box2.CenteredAround(coords.Position, new Vector2(0.4f, 0.4f));
        var hits = _lookup.GetEntitiesIntersecting(coords.MapId, bounds, LookupFlags.Static | LookupFlags.Dynamic);
        foreach (var hit in hits)
        {
            if (!_physicsQuery.TryComp(hit, out var body) || !body.Hard)
                continue;

            if ((body.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
                return false;
        }

        return true;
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
