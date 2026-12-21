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

        EntityUid? best = brain.Target;
        var bestScore = best != null ? ScoreTarget(uid, brain, xform, best.Value) : float.MinValue;

        foreach (var hostile in _faction.GetNearbyHostiles(uid, brain.AggroVisionRadius))
            ConsiderTarget(uid, brain, xform, hostile, ref best, ref bestScore);

        _nearby.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, brain.AggroVisionRadius, _nearby);
        foreach (var candidate in _nearby)
        {
            if (candidate == uid)
                continue;

            if (IsMechThreat(uid, candidate) || IsBorgThreat(uid, candidate) || candidate == brain.LastAttacker)
                ConsiderTarget(uid, brain, xform, candidate, ref best, ref bestScore);
        }

        if (best == null && brain.LastAttacker is { } attacker && Exists(attacker) && IsAliveCombatant(attacker))
            best = ResolveCombatBody(attacker);

        brain.Target = best;
        if (best != null && _xformQuery.TryComp(best.Value, out var bestXform))
            brain.ThreatCoordinates = bestXform.Coordinates;

        WriteBlackboardTarget(uid, brain.Target);
    }

    private void ConsiderTarget(
        EntityUid uid,
        FishNpcBrainComponent brain,
        TransformComponent xform,
        EntityUid candidate,
        ref EntityUid? best,
        ref float bestScore)
    {
        var body = ResolveCombatBody(candidate);
        if (!IsValidTarget(uid, body, brain, xform))
            return;

        var score = ScoreTarget(uid, brain, xform, body);
        if (score <= bestScore)
            return;

        bestScore = score;
        best = body;
    }

    private float ScoreTarget(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, EntityUid target)
    {
        var score = 0f;
        if (target == brain.LastAttacker)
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
        if (!Exists(target) || target == uid || !IsAliveCombatant(target))
            return false;

        if (!_xformQuery.TryComp(target, out var targetXform) || targetXform.MapID != xform.MapID)
            return false;

        if (!xform.Coordinates.TryDistance(EntityManager, targetXform.Coordinates, out var dist))
            return false;

        if (dist > brain.AggroVisionRadius * 1.25f)
            return false;

        // Недавний атакующий остаётся целью и без прямой видимости.
        if (target == brain.LastAttacker)
            return true;

        return HasLos(uid, target);
    }

    private bool IsAliveCombatant(EntityUid uid)
    {
        if (_mobStateQuery.TryComp(uid, out var state))
            return state.CurrentState == MobState.Alive;

        return HasComp<MechComponent>(uid) || HasComp<BorgChassisComponent>(uid);
    }

    /// <summary>
    /// Мех без фракции и пилот в контейнере иначе выпадают из обычного поиска HTN.
    /// </summary>
    private bool IsMechThreat(EntityUid npc, EntityUid candidate)
    {
        if (!HasComp<MechComponent>(candidate))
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
