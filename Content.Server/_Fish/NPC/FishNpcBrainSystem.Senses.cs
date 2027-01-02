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
            var threat = AnchorPoint(uid, args.Epicenter);
            brain.ThreatCoordinates = threat;
            RememberThreat(brain, _timing.CurTime);
            ShareThreat(brain, null);
        }
    }

    private void OnGunShutdown(Entity<GunComponent> ent, ref ComponentShutdown args)
    {
        ForgetHeardShots(ent.Owner);
    }

    /// <summary>
    /// Направленный GunShotEvent уже занят достижениями, поэтому выстрел слышим по смене LastFire.
    /// LastFire меняется только после реального выстрела, а NextFire двигают ещё смена режима и передёргивание.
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

            if (!_gun.TryGetGun(other, out var gun) || !TryHearShot(uid, gun, curTime))
                continue;

            if (!_xformQuery.TryComp(other, out var otherXform))
                continue;

            var attacker = ResolveCombatBody(other);
            // Истёкший атакующий не должен блокировать запись нового источника угрозы.
            if (brain.LastAttacker is not { } current || current == attacker || !IsRecentAttacker(brain, current))
                RememberAttacker(brain, attacker, curTime);
            brain.ThreatCoordinates = AnchorPoint(uid, _transform.GetMapCoordinates(otherXform));
            RememberThreat(brain, curTime);
            ShareThreat(brain, attacker);
            return;
        }
    }

    private bool TryHearShot(EntityUid listener, Entity<GunComponent> gun, TimeSpan curTime)
    {
        var lastFire = gun.Comp.LastFire;
        if (lastFire == TimeSpan.Zero)
            return false;

        var key = (listener, gun.Owner);
        if (_heardLastFire.TryGetValue(key, out var heard) && heard == lastFire)
            return false;

        _heardLastFire[key] = lastFire;

        // Первый раз видим ствол: старый выстрел не считаем свежим звуком.
        return lastFire >= curTime - TimeSpan.FromSeconds(0.6);
    }

    private void ForgetHeardShots(EntityUid uid)
    {
        _heardLastFireRemove.Clear();
        foreach (var key in _heardLastFire.Keys)
        {
            if (key.Listener == uid || key.Gun == uid)
                _heardLastFireRemove.Add(key);
        }

        foreach (var key in _heardLastFireRemove)
            _heardLastFire.Remove(key);
    }

    private void HearHostile(EntityUid source, EntityCoordinates coords, MapId mapId, bool wake)
    {
        var threatMap = _transform.ToMapCoordinates(coords);
        _nearby.Clear();
        _lookup.GetEntitiesInRange(coords, 24f, _nearby);
        foreach (var uid in _nearby)
        {
            if (uid == source || !_brainQuery.TryComp(uid, out var brain) || !_xformQuery.TryComp(uid, out var xform))
                continue;

            if (xform.MapID != mapId || !_mobState.IsAlive(uid))
                continue;

            if (_faction.IsEntityFriendly(uid, source))
                continue;

            var self = _transform.GetMapCoordinates(xform);
            if (self.MapId != threatMap.MapId || (self.Position - threatMap.Position).Length() > brain.HearingRadius)
                continue;

            if (wake)
                WakeIfNeeded(uid);

            var attacker = ResolveCombatBody(source);
            // Истёкший атакующий не должен блокировать запись нового источника угрозы.
            if (brain.LastAttacker is not { } current || current == attacker || !IsRecentAttacker(brain, current))
                RememberAttacker(brain, attacker, _timing.CurTime);
            brain.ThreatCoordinates = AnchorPoint(uid, threatMap);
            RememberThreat(brain, _timing.CurTime);
            ShareThreat(brain, attacker);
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

            if (_faction.IsEntityFriendly(uid, other))
                continue;

            if (!IsHostileFaction(uid, other) && !IsMechThreat(uid, other) && !IsBorgThreat(uid, other))
                continue;

            if (!_physicsQuery.TryComp(other, out var physics) || physics.LinearVelocity.LengthSquared() < 0.35f)
                continue;

            if (HasLos(uid, other))
                continue;

            if (!_xformQuery.TryComp(other, out var otherXform))
                continue;

            brain.ThreatCoordinates = AnchorPoint(uid, _transform.GetMapCoordinates(otherXform));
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
