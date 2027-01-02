using System.Numerics;
using Content.Server._Sunrise.Boss.Components;
using Content.Server.NPC.Components;
using Content.Shared._Fish.NPC;
using Content.Shared.Actions.Components;
using Content.Shared.Blocking.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Ensnaring.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    public static FishNpcFactionStyle ClassifyFaction(string faction)
    {
        if (faction.Contains("Pirate", StringComparison.OrdinalIgnoreCase))
            return FishNpcFactionStyle.Pirate;
        if (faction.Contains("Soviet", StringComparison.OrdinalIgnoreCase))
            return FishNpcFactionStyle.Soviet;
        if (faction.Contains("Silicon", StringComparison.OrdinalIgnoreCase))
            return FishNpcFactionStyle.Silicon;
        return FishNpcFactionStyle.Generic;
    }

    private void ResolveFactionStyle(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (brain.FactionStyleResolved)
            return;

        brain.FactionStyleResolved = true;
        if (_factionQuery.TryComp(uid, out var faction))
            brain.FactionStyle = ClassifyFaction(GetPrimaryFaction(faction));
    }

    private static float GetRetreatFraction(FishNpcBrainComponent brain)
    {
        return brain.FactionStyle == FishNpcFactionStyle.Silicon ? 0.18f : brain.RetreatHealthFraction;
    }

    private bool IsImpaired(EntityUid uid)
    {
        return HasComp<StunnedComponent>(uid) ||
               _stun.IsParalyzed(uid) ||
               HasComp<KnockedDownComponent>(uid) ||
               _status.HasEffectComp<FlashedStatusEffectComponent>(uid);
    }

    private void TryUseBossActions(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (brain.Target is not { } target)
            return;

        if (!Exists(target) || !TryComp<NPCUseActionWhenTargetInRangeComponent>(uid, out var actions))
            return;

        foreach (var actionWhenTargetInRange in actions.Actions)
        {
            // Гранаты и дым мозг применяет отдельно, с учётом отката действия.
            if (_virtualStorage.IsGrenadeAction(actionWhenTargetInRange.ActionId))
                continue;

            if (actionWhenTargetInRange.ActionEnt is not { } actionEnt ||
                !TryComp<ActionComponent>(actionEnt, out var action) ||
                !_actions.ValidAction((actionEnt, action)))
                continue;

            if (!Exists(target))
                return;

            // Дистанцию считаем в общих координатах: локальные X/Y расходятся, если цели на разных сетках.
            if (GetDistance(uid, target, Transform(uid)) is not { } distance)
                continue;

            if (actionWhenTargetInRange.MaxRange != 0f && distance > actionWhenTargetInRange.MaxRange ||
                actionWhenTargetInRange.MinRange != 0f && distance < actionWhenTargetInRange.MinRange)
                continue;

            if (TryComp<InstantActionComponent>(actionEnt, out var instantAction))
            {
                _actions.PerformAction(uid, (actionEnt, action), instantAction.Event, predicted: false);
                continue;
            }

            if (!HasComp<WorldTargetActionComponent>(actionEnt))
                continue;

            _actions.SetEventTarget(actionEnt, target);
            _actions.PerformAction(uid, (actionEnt, action), predicted: false);
        }
    }

    private bool ShouldBreach(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform)
    {
        if (brain.ThreatCoordinates == null && brain.Target == null)
            return false;

        if (brain.Target != null && HasLos(uid, brain.Target.Value))
            return false;

        return TryFindBlockingDoor(uid, brain, xform, out _);
    }

    private bool TryFindBlockingDoor(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, out EntityUid door)
    {
        door = default;
        _nearby.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, 2.4f, _nearby);

        EntityCoordinates? goal = brain.Target != null && _xformQuery.TryComp(brain.Target.Value, out var targetXform)
            ? targetXform.Coordinates
            : brain.ThreatCoordinates;

        var best = float.MaxValue;
        foreach (var other in _nearby)
        {
            if (!TryComp<DoorComponent>(other, out var doorComp) || doorComp.State == DoorState.Open)
                continue;

            if (!_doors.CanOpen(other, doorComp, user: uid, quiet: true))
                continue;

            if (!_xformQuery.TryComp(other, out var doorXform))
                continue;

            // Дверь должна стоять по пути к угрозе, а не просто рядом.
            if (goal is { } dest)
            {
                if (!xform.Coordinates.TryDistance(EntityManager, dest, out var selfToGoal) ||
                    !doorXform.Coordinates.TryDistance(EntityManager, dest, out var doorToGoal) ||
                    doorToGoal > selfToGoal + 0.4f)
                    continue;
            }

            if (!xform.Coordinates.TryDistance(EntityManager, doorXform.Coordinates, out var doorDist) || doorDist >= best)
                continue;

            best = doorDist;
            door = other;
        }

        return door != default;
    }

    private void ExecuteBreach(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (!TryFindBlockingDoor(uid, brain, xform, out var door))
            return;

        if (_doors.CanOpen(door, user: uid, quiet: true))
        {
            _doors.TryOpen(door, user: uid);
            Speak(uid, brain, "fish-npc-brain-door");
        }

        if (brain.Role is FishNpcSquadRole.Support or FishNpcSquadRole.Leader)
        {
            if (brain.Target != null && HasLos(uid, brain.Target.Value))
                TryBurstAt(uid, brain, brain.Target.Value, curTime);
            else if (brain.ThreatCoordinates is { } threat)
                SuppressToward(uid, brain, threat, curTime);
            return;
        }

        TryThrowGrenade(uid, brain, preferSmoke: brain.FactionStyle != FishNpcFactionStyle.Pirate, curTime);
        if (_xformQuery.TryComp(door, out var doorXform))
            SteerTo(uid, doorXform.Coordinates);

        if (brain.Target != null && HasLos(uid, brain.Target.Value))
            TryBurstAt(uid, brain, brain.Target.Value, curTime);
    }

    private void ExecuteSquadRetreat(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (brain.ThreatCoordinates is not { } threat)
            return;

        var myPos = _transform.GetWorldPosition(xform);
        var threatPos = _transform.ToMapCoordinates(threat).Position;
        var away = myPos - threatPos;
        if (away.LengthSquared() < 0.01f)
            away = new Vector2(0f, 1f);

        var retreatMap = _transform.GetMapCoordinates(xform);
        var dest = AnchorPoint(uid, new MapCoordinates(retreatMap.Position + away.Normalized() * 7f, retreatMap.MapId));
        if (TryFindCover(uid, xform, threat, out var cover))
            dest = cover;

        SteerTo(uid, dest);
        if (brain.Role != FishNpcSquadRole.Rear)
            SuppressToward(uid, brain, threat, curTime);
    }

    private void ExecutePatrol(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        ClearCombat(uid);
        var origin = _transform.GetMapCoordinates(xform);
        var angle = (float) (curTime.TotalSeconds * 0.35 + uid.Id * 0.7);
        var point = origin.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 4f;
        SteerTo(uid, AnchorPoint(uid, new MapCoordinates(point, origin.MapId)));
    }

    private void ExecuteRecover(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform)
    {
        ClearCombat(uid);
        if (brain.ThreatCoordinates is { } threat && TryFindCover(uid, xform, threat, out var cover))
            SteerTo(uid, cover);
        else
            _steering.Unregister(uid);
    }

    private bool TryFindDragTarget(EntityUid uid, FishNpcBrainComponent brain, out EntityUid target)
    {
        target = default;
        if (!TryFindWoundedAlly(uid, brain, out var patient))
            return false;

        if (!_xformQuery.TryComp(uid, out var self) || !_xformQuery.TryComp(patient, out var patientXform))
            return false;

        if (!self.Coordinates.TryDistance(EntityManager, patientXform.Coordinates, out var dist) || dist > 8f)
            return false;

        // Тащим, только если раненый ещё не в укрытии.
        if (brain.ThreatCoordinates is { } threat && IsInCover(patient, patientXform, threat))
            return false;

        target = patient;
        return true;
    }

    private void ExecuteDrag(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform)
    {
        if (brain.HealTarget is not { } patient || !Exists(patient))
            return;

        SteerTo(uid, new EntityCoordinates(patient, Vector2.Zero));
        if (!_xformQuery.TryComp(patient, out var patientXform) ||
            !xform.Coordinates.TryDistance(EntityManager, patientXform.Coordinates, out var dist) ||
            dist > 1.5f)
            return;

        // Без успешного захвата к укрытию не идём: иначе NPC бросает пациента и говорит о переноске.
        if (!_pulling.TryStartPull(uid, patient))
            return;

        if (brain.ThreatCoordinates is { } threat && TryFindCover(uid, xform, threat, out var cover))
            SteerTo(uid, cover);

        Speak(uid, brain, "fish-npc-brain-drag");
    }

    private bool TargetInSmoke(EntityUid uid, FishNpcBrainComponent brain, EntityUid target)
    {
        var curTime = _timing.CurTime;
        if (brain.CachedSmokeTarget == target && curTime < brain.NextSmokeCheck)
            return brain.CachedTargetInSmoke;

        brain.CachedSmokeTarget = target;
        brain.NextSmokeCheck = curTime + TimeSpan.FromSeconds(GearCheckInterval);
        if (HasComp<SmokeAffectedComponent>(uid) || HasComp<SmokeAffectedComponent>(target))
        {
            brain.CachedTargetInSmoke = true;
            return true;
        }

        // Дым мешает только когда он реально закрывает линию до цели.
        brain.CachedTargetInSmoke = !HasLos(uid, target) && NearbySmoke(uid);
        return brain.CachedTargetInSmoke;
    }

    private bool NearbySmoke(EntityUid uid)
    {
        if (!_xformQuery.TryComp(uid, out var self))
            return false;

        _nearby.Clear();
        _lookup.GetEntitiesInRange(self.Coordinates, 2.5f, _nearby);
        foreach (var other in _nearby)
        {
            if (HasComp<SmokeComponent>(other))
                return true;
        }

        return false;
    }

    private void TryUseUtilityGear(EntityUid uid, FishNpcBrainComponent brain, TimeSpan curTime)
    {
        if (brain.Target is not { } target)
            return;

        var dist = GetDistance(uid, target, Transform(uid)) ?? 99f;
        if (dist <= 6f && TryFindByComponent<EnsnaringComponent>(uid, out var bola) &&
            !HasComp<FishNpcVirtualItemComponent>(bola) &&
            EnsureHeld(uid, bola))
        {
            _hands.TryDrop((uid, null), bola, checkActionBlocker: false);
            if (!_throwing.TryThrow(bola, new EntityCoordinates(target, Vector2.Zero), baseThrowSpeed: 8f, user: uid))
            {
                _hands.TryPickupAnyHand(uid, bola, checkActionBlocker: false);
                return;
            }

            Speak(uid, brain, "fish-npc-brain-bola");
            return;
        }

        if (dist <= 6f && _virtualStorage.TryHoldItem(uid, FishNpcVirtualItemKind.Bola, out var virtualBola))
        {
            if (_virtualStorage.TryThrowHeldBola(uid, virtualBola, target))
                Speak(uid, brain, "fish-npc-brain-bola");
            return;
        }

        if (dist <= 1.8f && TryFindStunTool(uid, out var stun) &&
            !HasComp<FishNpcVirtualItemComponent>(stun) &&
            EnsureHeld(uid, stun))
        {
            _interaction.UseInHandInteraction(uid, stun, checkCanUse: false, checkCanInteract: false);
            if (TryComp<MeleeWeaponComponent>(stun, out var weapon) && weapon.NextAttack <= curTime)
                _melee.AttemptLightAttack(uid, stun, weapon, target);
            Speak(uid, brain, "fish-npc-brain-stun");
            return;
        }

        if (dist <= 1.8f && _virtualStorage.HasCharge(uid, FishNpcVirtualItemKind.Stun) &&
            _virtualStorage.TryHoldItem(uid, FishNpcVirtualItemKind.Stun, out var virtualStun))
        {
            _virtualStorage.TryActivateStun(virtualStun, uid);
            if (TryComp<MeleeWeaponComponent>(virtualStun, out var virtualWeapon) && virtualWeapon.NextAttack <= curTime &&
                _melee.AttemptLightAttack(uid, virtualStun, virtualWeapon, target))
            {
                _virtualStorage.TrySpend(uid, FishNpcVirtualItemKind.Stun);
            }

            Speak(uid, brain, "fish-npc-brain-stun");
        }
    }

    private void TryReadyShield(EntityUid uid, FishNpcBrainComponent brain)
    {
        // Поднятый щит якорит NPC, поэтому поднимаем его только на месте.
        if (brain.Mode is not (FishNpcMode.Suppress or FishNpcMode.HoldChoke))
            return;

        if (HasComp<NPCSteeringComponent>(uid))
            return;

        if (TryFindByComponent<BlockingComponent>(uid, out var shield) &&
            !HasComp<FishNpcVirtualItemComponent>(shield))
        {
            // Щит берём во вторую руку, чтобы не бросать оружие.
            _hands.TryPickupAnyHand(uid, shield, checkActionBlocker: false);
            RaiseHeldShield(uid, shield);
            return;
        }

        if (!_virtualStorage.HasCharge(uid, FishNpcVirtualItemKind.Shield) &&
            !(_virtualStorage.TryGetSlot(uid, FishNpcVirtualItemKind.Shield, out var shieldSlot) &&
              shieldSlot.Spawned is { } spawned && Exists(spawned)))
            return;

        if (_virtualStorage.TryHoldItem(uid, FishNpcVirtualItemKind.Shield, out var virtualShield))
            RaiseHeldShield(uid, virtualShield);
    }

    private void RaiseHeldShield(EntityUid uid, EntityUid shield)
    {
        if (TryComp<BlockingComponent>(shield, out var blocking) && !blocking.IsRaised)
            _blocking.RaiseShield((shield, blocking), uid);
    }

    private void LowerShields(EntityUid uid, bool spendVirtualCharge = true)
    {
        foreach (var item in EnumerateGear(uid))
        {
            if (!TryComp<BlockingComponent>(item, out var blocking) || !blocking.IsRaised)
                continue;

            // LowerShield сбрасывает IsRaised, поэтому расход виртуального щита фиксируем до опускания.
            if (spendVirtualCharge && HasComp<FishNpcVirtualItemComponent>(item))
                _virtualStorage.TrySpend(uid, FishNpcVirtualItemKind.Shield);

            _blocking.LowerShield((item, blocking), uid);
        }
    }

    private void StowAllVirtualGear(EntityUid uid)
    {
        foreach (FishNpcVirtualItemKind kind in Enum.GetValues<FishNpcVirtualItemKind>())
            _virtualStorage.StowItem(uid, kind);
    }

    private void StowUnusedVirtualGear(EntityUid uid, FishNpcBrainComponent brain)
    {
        var shieldMode = brain.Mode is FishNpcMode.Suppress or FishNpcMode.HoldChoke;
        if (!shieldMode)
        {
            if (_virtualStorage.TryGetSlot(uid, FishNpcVirtualItemKind.Shield, out var shieldSlot) &&
                shieldSlot.Spawned is { } shield &&
                _hands.IsHolding(uid, shield) &&
                shieldSlot.Charges > 0 &&
                TryComp<BlockingComponent>(shield, out var blocking) &&
                blocking.IsRaised)
            {
                // Заряд тратим только если щит реально поднимали, а не просто держали.
                _virtualStorage.TrySpend(uid, FishNpcVirtualItemKind.Shield);
                _blocking.LowerShield((shield, blocking), uid);
            }

            _virtualStorage.StowItem(uid, FishNpcVirtualItemKind.Shield);
        }

        if (brain.Mode != FishNpcMode.Medic && _timing.CurTime >= brain.HealBusyUntil)
            _virtualStorage.StowItem(uid, FishNpcVirtualItemKind.Medical);

        if (brain.Mode != FishNpcMode.CqcMelee && !IsFireMode(brain.Mode))
            _virtualStorage.StowItem(uid, FishNpcVirtualItemKind.Stun);
    }

    private void EnsureCombatHandFree(EntityUid uid)
    {
        if (!_hands.TryGetActiveItem(uid, out var held) ||
            !TryComp<FishNpcVirtualItemComponent>(held, out var marker))
            return;

        if (marker.Kind == FishNpcVirtualItemKind.Stun)
            return;

        foreach (var hand in _hands.EnumerateHands(uid))
        {
            if (hand == _hands.GetActiveHand(uid))
                continue;

            var other = _hands.GetHeldItem(uid, hand);
            if (other == null || (TryComp<MeleeWeaponComponent>(other, out var melee) && !melee.MustBeEquippedToUse))
            {
                _hands.TrySetActiveHand(uid, hand);
                return;
            }
        }
    }

    private bool TryGetCombatWeapon(EntityUid uid, out EntityUid weaponUid, out MeleeWeaponComponent weapon)
    {
        EnsureCombatHandFree(uid);
        if (_melee.TryGetWeapon(uid, out weaponUid, out var melee))
        {
            weapon = melee;
            return true;
        }

        weapon = null!;
        return false;
    }

    private bool TryFindStunTool(EntityUid uid, out EntityUid tool)
    {
        tool = default;
        foreach (var item in EnumerateGear(uid))
        {
            if (!_metaQuery.TryComp(item, out var meta) || meta.EntityPrototype is not { } proto)
                continue;

            if (!proto.ID.Contains("Stun", StringComparison.OrdinalIgnoreCase) &&
                !proto.ID.Contains("Baton", StringComparison.OrdinalIgnoreCase))
                continue;

            tool = item;
            return true;
        }

        return false;
    }

    private bool TryFindByComponent<T>(EntityUid uid, out EntityUid item) where T : Component
    {
        item = default;
        foreach (var gear in EnumerateGear(uid))
        {
            if (HasComp<FishNpcVirtualItemComponent>(gear) || !HasComp<T>(gear))
                continue;

            item = gear;
            return true;
        }

        return false;
    }

    private bool TryFindLoadedGun(EntityUid uid, out EntityUid gun)
    {
        gun = default;
        foreach (var item in EnumerateGear(uid))
        {
            if (!HasComp<GunComponent>(item))
                continue;

            var ammoEv = new GetAmmoCountEvent();
            RaiseLocalEvent(item, ref ammoEv);
            if (ammoEv.Count <= 0)
                continue;

            gun = item;
            return true;
        }

        return false;
    }

    private bool TrySwapToLoadedGun(EntityUid uid)
    {
        if (!TryFindLoadedGun(uid, out var gun))
            return false;

        // Оружие может лежать в неактивной руке: без выбора руки стрельба продолжит брать пустой ствол.
        if (!_hands.IsHolding((uid, null), gun) && !EnsureHeld(uid, gun))
            return false;

        return _hands.TrySelect(uid, gun);
    }

}
