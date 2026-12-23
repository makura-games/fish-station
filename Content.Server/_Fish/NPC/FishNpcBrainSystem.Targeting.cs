using Content.Shared._Fish.NPC;
using Content.Shared.Damage.Components;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs;
using Content.Shared.NPC.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    /// <summary>
    /// Ищет врага по фракции, а также мехов, боргов и недавних атакующих.
    /// Приоритет: стрелок, медик, мех или борг, затем ближайший.
    /// </summary>
    private void RefreshTarget(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform)
    {
        if (brain.Target != null && !IsValidTarget(uid, brain.Target.Value, brain, xform))
            brain.Target = null;

        // Сначала оцениваем кандидатов без луча видимости, иначе толпа на одной клетке
        // заставляет каждого NPC проверять LOS до всех остальных и роняет тест спавна.
        _targetCandidates.Clear();
        _targetSeen.Clear();

        if (brain.Target is { } current && IsPotentialTarget(uid, current, brain, xform))
            RememberCandidate(uid, brain, xform, current);

        foreach (var hostile in _faction.GetNearbyHostiles(uid, brain.AggroVisionRadius))
            RememberCandidate(uid, brain, xform, hostile);

        _nearby.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, brain.AggroVisionRadius, _nearby);
        foreach (var candidate in _nearby)
        {
            if (candidate == uid)
                continue;

            if (IsMechThreat(uid, candidate) || IsBorgThreat(uid, candidate) || candidate == brain.LastAttacker)
                RememberCandidate(uid, brain, xform, candidate);
        }

        _targetCandidates.Sort(static (left, right) => right.Score.CompareTo(left.Score));

        EntityUid? best = null;
        foreach (var candidate in _targetCandidates)
        {
            // Недавний атакующий остаётся целью даже без прямой видимости, пока жива память угрозы.
            if (IsRecentAttacker(brain, candidate.Uid))
            {
                best = candidate.Uid;
                break;
            }
        }

        if (best == null)
            best = FindVisibleTarget(uid, brain);

        // Бюджет LOS мог не дойти до видимой цели: не сбрасываем уже подтверждённую.
        if (best == null &&
            brain.Target is { } previous &&
            IsValidTarget(uid, previous, brain, xform))
        {
            best = previous;
        }

        if (best == null && brain.LastAttacker is { } attacker && Exists(attacker) && IsRecentAttacker(brain, ResolveCombatBody(attacker)))
        {
            var body = ResolveCombatBody(attacker);
            if (IsValidTarget(uid, body, brain, xform))
                best = body;
        }

        brain.Target = best;
        if (best != null && _xformQuery.TryComp(best.Value, out var bestXform))
            brain.ThreatCoordinates = AnchorPoint(uid, _transform.GetMapCoordinates(bestXform));

        WriteBlackboardTarget(uid, brain.Target);
    }

    private EntityUid? FindVisibleTarget(EntityUid uid, FishNpcBrainComponent brain)
    {
        var count = _targetCandidates.Count;
        if (count == 0)
        {
            brain.TargetLosCursor = 0;
            return null;
        }

        var start = Math.Abs(brain.TargetLosCursor) % count;
        var losChecks = 0;
        for (var i = 0; i < count; i++)
        {
            if (losChecks >= MaxTargetLosChecks)
                break;

            var candidate = _targetCandidates[(start + i) % count];
            if (IsRecentAttacker(brain, candidate.Uid))
                continue;

            losChecks++;
            if (!HasLos(uid, candidate.Uid))
                continue;

            brain.TargetLosCursor = 0;
            return candidate.Uid;
        }

        // Следующий шаг продолжает обход, иначе видимая цель с меньшей оценкой никогда не проверяется.
        brain.TargetLosCursor = (start + losChecks) % count;
        return null;
    }

    private void RememberCandidate(
        EntityUid uid,
        FishNpcBrainComponent brain,
        TransformComponent xform,
        EntityUid candidate)
    {
        var body = ResolveCombatBody(candidate);
        if (!IsPotentialTarget(uid, body, brain, xform) || !_targetSeen.Add(body))
            return;

        _targetCandidates.Add((body, ScoreTarget(uid, brain, xform, body)));
    }

    private float ScoreTarget(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, EntityUid target)
    {
        var score = 0f;
        if (IsRecentAttacker(brain, target))
            score += 120f;

        if (_gun.TryGetGun(target, out _))
            score += 45f;

        if (HasComp<MechComponent>(target) || HasComp<BorgChassisComponent>(target))
            score += 35f;

        if (LooksLikeMedic(target))
            score += 30f;

        if (GetDistance(uid, target, xform) is { } dist)
            score -= dist;

        if (brain.Target == target)
            score += 8f;

        if (_squads.TryGetValue(brain.SquadId, out var squad) && squad.FocusTarget == target)
            score += 80f;

        return score;
    }

    private bool IsValidTarget(EntityUid uid, EntityUid target, FishNpcBrainComponent brain, TransformComponent xform)
    {
        if (!IsPotentialTarget(uid, target, brain, xform))
            return false;

        // Недавний атакующий остаётся целью и без прямой видимости, пока не истекла память угрозы.
        if (IsRecentAttacker(brain, target))
            return true;

        return HasLos(uid, target);
    }

    private bool IsRecentAttacker(FishNpcBrainComponent brain, EntityUid target)
    {
        return brain.LastAttacker == target &&
               _timing.CurTime - brain.LastAttackerAt <= TimeSpan.FromSeconds(brain.ThreatMemorySeconds);
    }

    private static void RememberAttacker(FishNpcBrainComponent brain, EntityUid attacker, TimeSpan curTime)
    {
        brain.LastAttacker = attacker;
        brain.LastAttackerAt = curTime;
    }

    private bool IsPotentialTarget(EntityUid uid, EntityUid target, FishNpcBrainComponent brain, TransformComponent xform)
    {
        if (!Exists(target) || target == uid || !IsAliveCombatant(target))
            return false;

        if (!_xformQuery.TryComp(target, out var targetXform) || targetXform.MapID != xform.MapID)
            return false;

        if (!xform.Coordinates.TryDistance(EntityManager, targetXform.Coordinates, out var dist))
            return false;

        return dist <= brain.AggroVisionRadius * 1.25f;
    }

    private bool IsAliveCombatant(EntityUid uid)
    {
        if (_mobStateQuery.TryComp(uid, out var state))
            return state.CurrentState == MobState.Alive;

        if (TryComp<MechComponent>(uid, out var mech))
            return !mech.Broken;

        return HasComp<BorgChassisComponent>(uid);
    }

    /// <summary>
    /// Мех без фракции и пилот в контейнере иначе выпадают из обычного поиска HTN.
    /// </summary>
    private bool IsMechThreat(EntityUid npc, EntityUid candidate)
    {
        if (!TryComp<MechComponent>(candidate, out var mech) || mech.Broken)
            return false;

        if (IsHostileFaction(npc, candidate))
            return true;

        if (TryComp<VehicleComponent>(candidate, out var vehicle) &&
            vehicle.Operator is { } pilot &&
            IsHostileFaction(npc, pilot))
            return true;

        return false;
    }

    private bool IsBorgThreat(EntityUid npc, EntityUid candidate)
    {
        if (!HasComp<BorgChassisComponent>(candidate))
            return false;

        if (IsHostileFaction(npc, candidate))
            return true;

        // Некоторые шасси теряют фракцию, но продолжают убивать NPC.
        return !_factionQuery.HasComp(candidate);
    }

    private bool IsHostileFaction(EntityUid npc, EntityUid other)
    {
        if (!_factionQuery.TryComp(other, out var otherFaction))
            return false;

        if (_faction.IsEntityFriendly(npc, other))
            return false;

        foreach (var faction in otherFaction.Factions)
        {
            if (_faction.IsFactionHostile(faction.Id, npc))
                return true;
        }

        return false;
    }

    private EntityUid ResolveCombatBody(EntityUid uid)
    {
        if (TryComp<VehicleOperatorComponent>(uid, out var operatorComp) &&
            operatorComp.Vehicle is { } vehicle &&
            HasComp<MechComponent>(vehicle))
            return vehicle;

        return uid;
    }

    private EntityUid ResolveAttacker(EntityUid origin)
    {
        if (TryComp<VehicleOperatorComponent>(origin, out var operatorComp) &&
            operatorComp.Vehicle is { } vehicle)
            return vehicle;

        return origin;
    }

    private void WriteBlackboardTarget(EntityUid uid, EntityUid? target)
    {
        if (!TryComp<Content.Server.NPC.HTN.HTNComponent>(uid, out var htn))
            return;

        if (target is { } value)
            htn.Blackboard.SetValue("Target", value);
        else
            htn.Blackboard.Remove<EntityUid>("Target");
    }

    private bool HasLos(EntityUid uid, EntityUid target)
    {
        // Сущности в одной точке видят друг друга, луч по огромной куче фикстур не нужен.
        if (_xformQuery.TryComp(uid, out var selfXform) &&
            _xformQuery.TryComp(target, out var targetXform) &&
            selfXform.MapID == targetXform.MapID &&
            selfXform.Coordinates.TryDistance(EntityManager, targetXform.Coordinates, out var dist) &&
            dist <= 0.15f)
        {
            return true;
        }

        return _interaction.InRangeUnobstructed(uid, target, range: 40f);
    }

    private float? GetDistance(EntityUid uid, EntityUid target, TransformComponent xform)
    {
        if (!_xformQuery.TryComp(target, out var targetXform))
            return null;

        if (!xform.Coordinates.TryDistance(EntityManager, targetXform.Coordinates, out var dist))
            return null;

        return dist;
    }

    private bool LooksLikeMedic(EntityUid uid)
    {
        return _metaQuery.TryComp(uid, out var meta) &&
               meta.EntityPrototype is { } proto &&
               proto.ID.Contains("Medic", StringComparison.OrdinalIgnoreCase);
    }
}
