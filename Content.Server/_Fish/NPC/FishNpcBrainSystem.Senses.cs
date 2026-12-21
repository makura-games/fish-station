using Content.Server.NPC.HTN;
using Content.Shared._Fish.NPC;
using Content.Shared._Sunrise.Storyteller;
using Content.Shared.Chat;
using Content.Shared.Mobs;
using Content.Shared.NPC;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    /// <summary>
    /// Направленный GunShotEvent уже занят другой системой, поэтому выстрел слышим по свежему NextFire.
    /// </summary>
    private void ListenForGunfire(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        _nearby.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, brain.HearingRadius, _nearby);
        foreach (var other in _nearby)
        {
            if (other == uid || !IsAliveCombatant(other))
                continue;

            if (_faction.IsEntityFriendly(uid, other))
                continue;

            if (!_gun.TryGetGun(other, out var gun) || gun.Comp.NextFire <= curTime)
                continue;

            if (!_xformQuery.TryComp(other, out var otherXform))
                continue;

            brain.LastAttacker ??= ResolveCombatBody(other);
            brain.ThreatCoordinates = otherXform.Coordinates;
            RememberThreat(brain, curTime);
            ShareThreat(brain, ResolveCombatBody(other));
            return;
        }
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (!Exists(args.Source) || !_xformQuery.TryComp(args.Source, out var xform))
            return;

        // Свой отрядный чат не считаем угрозой.
        if (_brainQuery.HasComp(args.Source))
            return;

        HearHostile(args.Source, xform.Coordinates, xform.MapID, wake: true);
    }

    private void OnExplosion(SunriseExplosionEvent args)
    {
        var query = EntityQueryEnumerator<FishNpcBrainComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var brain, out var xform))
        {
            if (xform.MapID != args.Epicenter.MapId || !_mobState.IsAlive(uid))
                continue;

            var self = _transform.GetMapCoordinates(xform);
            var dist = (self.Position - args.Epicenter.Position).Length();
            if (dist > brain.HearingRadius + 8f)
                continue;

            WakeIfNeeded(uid);
            var threat = _transform.ToCoordinates(uid, args.Epicenter);
            brain.ThreatCoordinates = threat;
            RememberThreat(brain, _timing.CurTime);
            ShareThreat(brain, null);
        }
    }

    private void HearHostile(EntityUid source, EntityCoordinates coords, MapId mapId, bool wake)
    {
        var query = EntityQueryEnumerator<FishNpcBrainComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var brain, out var xform))
        {
            if (uid == source || xform.MapID != mapId || !_mobState.IsAlive(uid))
                continue;

            if (_faction.IsEntityFriendly(uid, source))
                continue;

            if (!xform.Coordinates.TryDistance(EntityManager, coords, out var dist) || dist > brain.HearingRadius)
                continue;

            if (wake)
                WakeIfNeeded(uid);

            brain.LastAttacker ??= ResolveCombatBody(source);
            brain.ThreatCoordinates = coords;
            RememberThreat(brain, _timing.CurTime);
            ShareThreat(brain, ResolveCombatBody(source));
        }
    }

    /// <summary>
    /// Шаги и движение за стеной дают сектор угрозы, даже если цели не видно.
    /// </summary>
    private void ListenForMovement(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        _nearby.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, brain.HearingRadius, _nearby);
        foreach (var other in _nearby)
        {
            if (other == uid || !IsAliveCombatant(other))
                continue;

            if (_brainQuery.HasComp(other) || _faction.IsEntityFriendly(uid, other))
                continue;

            if (!IsHostileFaction(uid, other) && !IsMechThreat(uid, other) && !IsBorgThreat(uid, other))
                continue;

            if (!_physicsQuery.TryComp(other, out var physics) || physics.LinearVelocity.LengthSquared() < 0.35f)
                continue;

            if (HasLos(uid, other))
                continue;

            if (!_xformQuery.TryComp(other, out var otherXform))
                continue;

            brain.ThreatCoordinates = otherXform.Coordinates;
            RememberThreat(brain, curTime);
            ShareThreat(brain, other);
            return;
        }
    }

    private void WakeIfNeeded(EntityUid uid)
    {
        if (HasComp<ActiveNPCComponent>(uid))
            return;

        if (TryComp<HTNComponent>(uid, out var htn))
            _npc.WakeNPC(uid, htn);
    }
}
