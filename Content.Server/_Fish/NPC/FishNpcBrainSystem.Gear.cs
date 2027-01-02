using Content.Shared._Fish.NPC;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Medical.Healing;
using Content.Shared.Storage;
using Content.Shared.Trigger.Components;
using Content.Shared.Power.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    private void ExecuteReload(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        if (brain.ThreatCoordinates is { } threat && !IsInCover(uid, xform, threat))
        {
            if (TryFindCover(uid, xform, threat, out var cover))
            {
                SteerTo(uid, cover);
                Speak(uid, brain, "fish-npc-brain-reload-cover");
                return;
            }
        }

        _steering.Unregister(uid);

        // Вшитый ствол экспедиции восстанавливает заряд сам, магазин с пола не нужен.
        if (HasInnateRecharge(uid))
        {
            Speak(uid, brain, "fish-npc-brain-reload");
            if (GetAmmoCount(uid) <= 0 && brain.Target != null)
                ExecuteCqc(uid, brain, curTime);
            return;
        }

        if (TrySwapToLoadedGun(uid))
        {
            Speak(uid, brain, "fish-npc-brain-swap");
            return;
        }

        if (TryReload(uid))
            Speak(uid, brain, "fish-npc-brain-reload");
        else if (brain.Target != null)
            ExecuteCqc(uid, brain, curTime);
    }

    private bool HasInnateRecharge(EntityUid uid)
    {
        if (!_gun.TryGetGun(uid, out var gun))
            return false;

        return HasComp<RechargeBasicEntityAmmoComponent>(gun) ||
               HasComp<BatterySelfRechargerComponent>(gun) ||
               HasComp<BatterySelfRechargerComponent>(uid);
    }

    private bool TryReload(EntityUid uid)
    {
        if (!_gun.TryGetGun(uid, out var gun))
            return false;

        if (GetAmmoCount(uid) > 0)
            return true;

        // Пустой магазин вынимаем использованием оружия в руке.
        _interaction.UseInHandInteraction(uid, gun, checkCanUse: false, checkCanInteract: false);

        if (!TryFindAmmo(uid, gun, out var ammo))
            return false;

        if (!EnsureHeld(uid, ammo))
            return false;

        var coords = Transform(gun).Coordinates;
        return _interaction.InteractUsing(uid, ammo, gun, coords, checkCanInteract: false, checkCanUse: false);
    }

    private bool TryFindAmmo(EntityUid uid, EntityUid gun, out EntityUid ammo)
    {
        ammo = default;
        foreach (var item in EnumerateGear(uid))
        {
            if (item == gun || item == uid)
                continue;

            if (HasComp<HealingComponent>(item) || HasComp<InjectorComponent>(item) || HasComp<TimerTriggerComponent>(item))
                continue;

            if (HasComp<BallisticAmmoProviderComponent>(item) || HasComp<CartridgeAmmoComponent>(item))
            {
                ammo = item;
                return true;
            }
        }

        return false;
    }

    private void TryThrowGrenade(EntityUid uid, FishNpcBrainComponent brain, bool preferSmoke, TimeSpan curTime)
    {
        var cooldown = brain.FactionStyle switch
        {
            FishNpcFactionStyle.Pirate => 8f,
            FishNpcFactionStyle.Soviet => 14f,
            _ => 12f,
        };

        if (curTime < brain.NextGrenade || brain.ThreatCoordinates is not { } threat)
            return;

        if (AllyNearThreat(brain, threat))
            return;

        // Сначала штатное действие моба: так же кидает вселившийся игрок.
        if (_virtualStorage.TryThrowPayload(uid, brain, threat, preferSmoke) ||
            (!preferSmoke && _virtualStorage.TryThrowPayload(uid, brain, threat, smoke: true)))
        {
            brain.NextGrenade = curTime + TimeSpan.FromSeconds(cooldown);
            Speak(uid, brain, preferSmoke ? "fish-npc-brain-smoke" : "fish-npc-brain-grenade");
            return;
        }

        if (!TryFindGrenade(uid, preferSmoke, out var grenade))
            return;

        if (!EnsureHeld(uid, grenade))
            return;

        if (!_trigger.ActivateTimerTrigger(grenade, uid))
            return;

        _hands.TryDrop((uid, null), grenade, checkActionBlocker: false);
        _throwing.TryThrow(grenade, threat, baseThrowSpeed: 8f, user: uid);
        brain.NextGrenade = curTime + TimeSpan.FromSeconds(cooldown);
        Speak(uid, brain, preferSmoke ? "fish-npc-brain-smoke" : "fish-npc-brain-grenade");
    }

    private bool TryFindGrenade(EntityUid uid, bool preferSmoke, out EntityUid grenade)
    {
        grenade = default;
        EntityUid? fallback = null;
        foreach (var item in EnumerateGear(uid))
        {
            if (!HasComp<TimerTriggerComponent>(item))
                continue;

            var smoke = _metaQuery.TryComp(item, out var meta) &&
                        meta.EntityPrototype is { } proto &&
                        proto.ID.Contains("Smoke", StringComparison.OrdinalIgnoreCase);

            if (preferSmoke && smoke)
            {
                grenade = item;
                return true;
            }

            fallback ??= item;
            if (!preferSmoke && !smoke)
            {
                grenade = item;
                return true;
            }
        }

        if (fallback == null)
            return false;

        grenade = fallback.Value;
        return true;
    }

    private bool AllyNearThreat(FishNpcBrainComponent brain, EntityCoordinates threat)
    {
        if (!_squads.TryGetValue(brain.SquadId, out var squad))
            return false;

        foreach (var member in squad.Members)
        {
            if (!_xformQuery.TryComp(member, out var xform))
                continue;

            if (xform.Coordinates.TryDistance(EntityManager, threat, out var dist) && dist < 2.5f)
                return true;
        }

        return false;
    }

    private void ExecuteMedic(EntityUid uid, FishNpcBrainComponent brain, TimeSpan curTime)
    {
        if (brain.HealTarget is not { } patient || !Exists(patient) || !_mobState.IsAlive(patient) || !CanTreatPatient(uid, patient))
        {
            brain.HealTarget = null;
            return;
        }

        // Во время перевязки стоим на месте, иначе BreakOnMove срывает лечение.
        if (curTime < brain.HealBusyUntil)
        {
            _steering.Unregister(uid);
            return;
        }

        if (!_xformQuery.TryComp(uid, out var self) ||
            !_xformQuery.TryComp(patient, out var patientXform) ||
            !self.Coordinates.TryDistance(EntityManager, patientXform.Coordinates, out var dist))
            return;

        if (dist > 1.6f)
        {
            SteerTo(uid, new EntityCoordinates(patient, System.Numerics.Vector2.Zero));
            return;
        }

        _steering.Unregister(uid);
        if (curTime < brain.NextHeal)
            return;

        if (TryFindMedical(uid, out var med) && EnsureHeld(uid, med))
        {
            if (!_interaction.InteractUsing(uid, med, patient, patientXform.Coordinates, checkCanInteract: false, checkCanUse: false))
                return;

            if (HasComp<FishNpcVirtualItemComponent>(med))
                _virtualStorage.TrySpend(uid, FishNpcVirtualItemKind.Medical);

            BeginHealBusy(uid, brain, med, curTime);
            Speak(uid, brain, "fish-npc-brain-heal");
            return;
        }

        if (!_virtualStorage.TryHoldItem(uid, FishNpcVirtualItemKind.Medical, out var virtualMed))
            return;

        if (!_virtualStorage.TryUseHeldMedical(uid, patient, virtualMed))
            return;

        _virtualStorage.TrySpend(uid, FishNpcVirtualItemKind.Medical);
        BeginHealBusy(uid, brain, virtualMed, curTime);
        Speak(uid, brain, "fish-npc-brain-heal");
    }

    private void BeginHealBusy(EntityUid uid, FishNpcBrainComponent brain, EntityUid med, TimeSpan curTime)
    {
        var delay = 3.2f;
        if (TryComp<HealingComponent>(med, out var healing))
            delay = (float) healing.Delay.TotalSeconds + 0.3f;

        brain.HealBusyUntil = curTime + TimeSpan.FromSeconds(delay);
        brain.NextHeal = brain.HealBusyUntil;
    }

    private bool TryFindWoundedAlly(EntityUid uid, FishNpcBrainComponent brain, out EntityUid patient)
    {
        patient = default;
        if (!_squads.TryGetValue(brain.SquadId, out var squad))
            return false;

        var worst = 0.7f;
        var found = false;
        foreach (var member in squad.Members)
        {
            if (member == uid || !_mobState.IsAlive(member))
                continue;

            var health = GetHealthFraction(member);
            if (health >= worst)
                continue;

            worst = health;
            patient = member;
            found = true;
        }

        return found;
    }

    private bool TryFindTreatableAlly(EntityUid uid, FishNpcBrainComponent brain, out EntityUid patient)
    {
        patient = default;
        if (!_squads.TryGetValue(brain.SquadId, out var squad))
            return false;

        var worst = 0.7f;
        var found = false;
        foreach (var member in squad.Members)
        {
            if (member == uid || !_mobState.IsAlive(member) || !CanTreatPatient(uid, member))
                continue;

            var health = GetHealthFraction(member);
            if (health >= worst)
                continue;

            worst = health;
            patient = member;
            found = true;
        }

        return found;
    }

    private bool CanTreatPatient(EntityUid medic, EntityUid patient)
    {
        if (TryFindMedical(medic, out var med))
            return CanTreatWith(med, patient);

        if (_virtualStorage.TryGetSlot(medic, FishNpcVirtualItemKind.Medical, out var slot) &&
            slot.Spawned is { } spawned &&
            Exists(spawned))
            return CanTreatWith(spawned, patient);

        // Виртуальный бинт ещё не выдан в руки: лечим только совместимый урон и кровотечение.
        return _virtualStorage.HasCharge(medic, FishNpcVirtualItemKind.Medical) && HasGauzeCompatibleWound(patient);
    }

    private bool CanTreatWith(EntityUid med, EntityUid patient)
    {
        if (TryComp<HealingComponent>(med, out var healing))
            return HealingApplies(healing, patient);

        return HasComp<InjectorComponent>(med);
    }

    private bool HealingApplies(HealingComponent healing, EntityUid patient)
    {
        if (_damageQuery.TryComp(patient, out var damageable))
        {
            var damage = _damageable.GetAllDamage((patient, damageable)).DamageDict;
            foreach (var type in healing.Damage.DamageDict)
            {
                if (damage.TryGetValue(type.Key, out var amount) &&
                    amount > 0 &&
                    (type.Key != "Mangleness" || type.Value < 0))
                    return true;
            }
        }

        if (!TryComp<BloodstreamComponent>(patient, out var blood))
            return false;

        return healing.BloodlossModifier < 0 && blood.BleedAmount > 0;
    }

    private bool HasGauzeCompatibleWound(EntityUid patient)
    {
        if (_damageQuery.TryComp(patient, out var damageable))
        {
            var damage = _damageable.GetAllDamage((patient, damageable)).DamageDict;
            if (damage.TryGetValue("Slash", out var slash) && slash > 0)
                return true;
            if (damage.TryGetValue("Piercing", out var piercing) && piercing > 0)
                return true;
            if (damage.TryGetValue("Bloodloss", out var bloodloss) && bloodloss > 0)
                return true;
        }

        return TryComp<BloodstreamComponent>(patient, out var blood) && blood.BleedAmount > 0;
    }

    private bool TryFindMedical(EntityUid uid, out EntityUid med)
    {
        med = default;
        foreach (var item in EnumerateGear(uid))
        {
            if (!HasComp<HealingComponent>(item) && !HasComp<InjectorComponent>(item))
                continue;

            med = item;
            return true;
        }

        return false;
    }

    private bool HasMedicalGear(EntityUid uid)
    {
        return TryFindMedical(uid, out _);
    }

    private bool EnsureHeld(EntityUid uid, EntityUid item)
    {
        if (_hands.IsHolding((uid, null), item))
            return true;

        if (!_hands.TryPickupAnyHand(uid, item, checkActionBlocker: false))
            return false;

        return _hands.IsHolding((uid, null), item);
    }

    private IEnumerable<EntityUid> EnumerateGear(EntityUid uid)
    {
        if (TryComp<HandsComponent>(uid, out var hands))
        {
            foreach (var held in _hands.EnumerateHeld((uid, hands)))
                yield return held;
        }

        foreach (var item in _inventory.GetHandOrInventoryEntities(uid))
        {
            yield return item;
            if (!TryComp<StorageComponent>(item, out var storage) || storage.Container == null)
                continue;

            foreach (var inner in storage.Container.ContainedEntities)
                yield return inner;
        }
    }
}
