using System.Numerics;
using Content.Server.Destructible;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Fish.NPC;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Fish.NPC;

/// <summary>
/// Хранит и постепенно восстанавливает виртуальное снаряжение экспедиционных NPC.
/// </summary>
public sealed partial class FishNpcVirtualStorageSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<FishNpcVirtualItemComponent> _virtualItemQuery = default!;

    private const float ThrownLifetimeSeconds = 18f;
    private bool _allowVirtualMove;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishNpcVirtualStorageComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<FishNpcVirtualStorageComponent, ComponentShutdown>(OnStorageShutdown);
        SubscribeLocalEvent<FishNpcVirtualStorageComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<FishNpcVirtualItemComponent, GettingPickedUpAttemptEvent>(OnVirtualPickup);
        SubscribeLocalEvent<FishNpcVirtualItemComponent, ComponentShutdown>(OnVirtualItemShutdown);
        SubscribeLocalEvent<FishNpcVirtualStorageComponent, ContainerIsRemovingAttemptEvent>(OnVirtualRemoveAttempt);
    }

    private void OnMapInit(Entity<FishNpcVirtualStorageComponent> ent, ref MapInitEvent args)
    {
        EnsureDefaultSlots(ent.Comp);
        _container.EnsureContainer<Container>(ent, FishNpcVirtualStorageComponent.ContainerId);
        foreach (var slot in ent.Comp.Slots)
        {
            slot.Charges = slot.MaxCharges;
            slot.NextRecharge = TimeSpan.Zero;
        }
    }

    private void OnStorageShutdown(Entity<FishNpcVirtualStorageComponent> ent, ref ComponentShutdown args)
    {
        PurgeVirtualItems(ent);
    }

    private void OnVirtualPickup(Entity<FishNpcVirtualItemComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (args.User != ent.Comp.Holder)
            args.Cancel();
    }

    private void OnVirtualRemoveAttempt(Entity<FishNpcVirtualStorageComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (args.Container.ID != FishNpcVirtualStorageComponent.ContainerId)
            return;

        if (!_allowVirtualMove)
            args.Cancel();
    }

    private void OnMobStateChanged(Entity<FishNpcVirtualStorageComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        ReturnHeldVirtualItems(ent);
        PurgeVirtualItems(ent);
    }

    private void OnVirtualItemShutdown(Entity<FishNpcVirtualItemComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<FishNpcVirtualStorageComponent>(ent.Comp.Holder, out var storage))
            return;

        foreach (var slot in storage.Slots)
        {
            if (slot.Spawned == ent.Owner)
                slot.Spawned = null;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var curTime = _timing.CurTime;

        var query = EntityQueryEnumerator<FishNpcVirtualStorageComponent>();
        while (query.MoveNext(out var uid, out var storage))
        {
            RechargeSlots(storage, curTime);
            TryRestoreInnateAmmo(uid, storage, curTime);
        }

        var items = EntityQueryEnumerator<FishNpcVirtualItemComponent>();
        while (items.MoveNext(out var itemUid, out var item))
        {
            if (item.DeleteAt != TimeSpan.Zero && curTime >= item.DeleteAt)
            {
                QueueDel(itemUid);
                continue;
            }

            // Если виртуальный предмет ушёл от владельца не броском, удаляем его, чтобы он не стал лутом.
            if (item.DeleteAt == TimeSpan.Zero && !IsStillOwned(itemUid, item.Holder))
                QueueDel(itemUid);
        }
    }

    /// <summary>
    /// Есть ли хотя бы один заряд выбранного типа.
    /// </summary>
    public bool HasCharge(EntityUid uid, FishNpcVirtualItemKind kind)
    {
        return TryGetSlot(uid, kind, out var slot) && slot.Charges > 0;
    }

    public bool TryGetSlot(EntityUid uid, FishNpcVirtualItemKind kind, out FishNpcVirtualSlot slot)
    {
        slot = default!;
        if (!TryComp<FishNpcVirtualStorageComponent>(uid, out var storage))
            return false;

        foreach (var candidate in storage.Slots)
        {
            if (candidate.Kind != kind)
                continue;

            slot = candidate;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Достаёт виртуальный предмет в скрытый контейнер владельца.
    /// </summary>
    public bool TryReadyItem(EntityUid uid, FishNpcVirtualItemKind kind, out EntityUid item)
    {
        item = default;
        if (!TryComp<FishNpcVirtualStorageComponent>(uid, out var storage) ||
            !TryGetSlot(uid, kind, out var slot) ||
            slot.Charges <= 0 ||
            slot.Item is not { } proto)
            return false;

        if (slot.Spawned is { } existing && Exists(existing))
        {
            item = existing;
            return true;
        }

        var spawned = Spawn(proto, Transform(uid).Coordinates);
        var marker = EnsureComp<FishNpcVirtualItemComponent>(spawned);
        marker.Holder = uid;
        marker.Kind = kind;

        // Виртуальный щит не должен рассыпаться в сталь и стекло.
        if (kind == FishNpcVirtualItemKind.Shield)
            RemComp<DestructibleComponent>(spawned);

        var container = _container.EnsureContainer<Container>(uid, FishNpcVirtualStorageComponent.ContainerId);
        if (!_container.Insert(spawned, container))
        {
            QueueDel(spawned);
            return false;
        }

        slot.Spawned = spawned;
        item = spawned;
        return true;
    }

    /// <summary>
    /// Тратит заряд после успешного использования.
    /// </summary>
    public bool TrySpend(EntityUid uid, FishNpcVirtualItemKind kind)
    {
        if (!TryGetSlot(uid, kind, out var slot) || slot.Charges <= 0)
            return false;

        slot.Charges--;
        if (slot.NextRecharge == TimeSpan.Zero)
            slot.NextRecharge = _timing.CurTime + TimeSpan.FromSeconds(slot.RechargeSeconds);

        if (slot.Charges <= 0 && slot.Spawned is { } spawned && Exists(spawned))
        {
            QueueDel(spawned);
            slot.Spawned = null;
        }

        return true;
    }

    /// <summary>
    /// Бросает гранату или дым: сначала готовое действие моба, затем виртуальный снаряд.
    /// </summary>
    public bool TryThrowPayload(EntityUid uid, FishNpcBrainComponent brain, EntityCoordinates target, bool smoke)
    {
        // Если действие уже выдано мобу, ждём его собственный откат и не дублируем бросок.
        if (HasPayloadAction(uid, smoke))
            return TryUsePayloadAction(uid, target, smoke);

        var kind = smoke ? FishNpcVirtualItemKind.Smoke : FishNpcVirtualItemKind.Grenade;
        if (!TryGetSlot(uid, kind, out var slot) || slot.Charges <= 0 || slot.Projectile is not { } projectile)
            return false;

        if (!_xformQuery.TryComp(uid, out var xform))
            return false;

        var from = _transform.GetMapCoordinates(xform);
        var to = _transform.ToMapCoordinates(target);
        if (from.MapId != to.MapId)
            return false;

        var dir = to.Position - from.Position;
        if (dir.LengthSquared() < 0.01f)
            dir = new Vector2(1f, 0f);

        var spawned = Spawn(projectile, xform.Coordinates);
        _gun.ShootProjectile(spawned, dir, Vector2.Zero, uid, uid, 8f);
        TrySpend(uid, kind);
        return true;
    }

    /// <summary>
    /// Использует уже выданное мобу действие гранаты или дыма, как при вселении игрока.
    /// </summary>
    public bool TryUsePayloadAction(EntityUid uid, EntityCoordinates target, bool smoke)
    {
        foreach (var action in _actions.GetActions(uid))
        {
            if (!_metaQuery.TryComp(action, out var meta) || meta.EntityPrototype is not { } proto)
                continue;

            if (!IsPayloadAction(proto.ID, smoke))
                continue;

            if (!_actions.ValidAction(action))
                continue;

            if (!TryComp<WorldTargetActionComponent>(action, out var world) || world.Event is not { } ev)
                continue;

            ev.Target = target;
            _actions.PerformAction(uid, action, ev, predicted: false);
            return ev.Handled;
        }

        return false;
    }

    public bool IsGrenadeAction(string prototypeId)
    {
        return prototypeId.Contains("Grenade", StringComparison.OrdinalIgnoreCase) ||
               prototypeId.Contains("Smoke", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Кладёт виртуальный предмет в руку владельца, не открывая его игрокам.
    /// </summary>
    public bool TryHoldItem(EntityUid uid, FishNpcVirtualItemKind kind, out EntityUid item)
    {
        item = default;
        if (!TryReadyItem(uid, kind, out item))
            return false;

        if (_hands.IsHolding(uid, item))
            return true;

        _allowVirtualMove = true;
        try
        {
            return _hands.TryPickupAnyHand(uid, item, checkActionBlocker: false) && _hands.IsHolding(uid, item);
        }
        finally
        {
            _allowVirtualMove = false;
        }
    }

    public bool TryUseHeldMedical(EntityUid uid, EntityUid patient, EntityUid item)
    {
        if (!_xformQuery.TryComp(patient, out var patientXform))
            return false;

        return _interaction.InteractUsing(uid, item, patient, patientXform.Coordinates, checkCanInteract: false, checkCanUse: false);
    }

    public bool TryThrowHeldBola(EntityUid uid, EntityUid item, EntityUid target)
    {
        if (!_hands.IsHolding(uid, item))
            return false;

        _hands.TryDrop(uid, item, checkActionBlocker: false);
        _throwing.TryThrow(item, new EntityCoordinates(target, Vector2.Zero), baseThrowSpeed: 8f, user: uid);

        if (_virtualItemQuery.TryComp(item, out var marker))
            marker.DeleteAt = _timing.CurTime + TimeSpan.FromSeconds(ThrownLifetimeSeconds);

        TrySpend(uid, FishNpcVirtualItemKind.Bola);
        return true;
    }

    public void TryActivateStun(EntityUid item, EntityUid user)
    {
        _toggle.TryActivate(item, user, predicted: false, showPopup: false);
    }

    public void ReturnHeldVirtualItems(EntityUid uid)
    {
        if (!TryComp<FishNpcVirtualStorageComponent>(uid, out var storage))
            return;

        var container = _container.EnsureContainer<Container>(uid, FishNpcVirtualStorageComponent.ContainerId);
        _allowVirtualMove = true;
        try
        {
            foreach (var slot in storage.Slots)
            {
                if (slot.Spawned is not { } spawned || !Exists(spawned))
                    continue;

                if (_hands.IsHolding(uid, spawned))
                    _hands.TryDrop(uid, spawned, checkActionBlocker: false);

                if (_container.TryGetContainingContainer(spawned, out var current) && current.Owner == uid)
                    continue;

                _container.Insert(spawned, container, force: true);
            }
        }
        finally
        {
            _allowVirtualMove = false;
        }
    }

    private void RechargeSlots(FishNpcVirtualStorageComponent storage, TimeSpan curTime)
    {
        foreach (var slot in storage.Slots)
        {
            if (slot.Charges >= slot.MaxCharges || slot.NextRecharge == TimeSpan.Zero || curTime < slot.NextRecharge)
                continue;

            slot.Charges++;
            slot.NextRecharge = slot.Charges >= slot.MaxCharges
                ? TimeSpan.Zero
                : slot.NextRecharge + TimeSpan.FromSeconds(slot.RechargeSeconds);
        }
    }

    private void TryRestoreInnateAmmo(EntityUid uid, FishNpcVirtualStorageComponent storage, TimeSpan curTime)
    {
        if (!TryGetSlot(uid, FishNpcVirtualItemKind.Ammo, out var slot) || slot.Charges <= 0)
            return;

        if (!_gun.TryGetGun(uid, out var gun))
            return;

        // Штатное восстановление уже есть у экспедиционного ствола.
        if (HasComp<RechargeBasicEntityAmmoComponent>(gun))
            return;

        if (!TryComp<BasicEntityAmmoProviderComponent>(gun, out var ammo) ||
            ammo.Count is null ||
            ammo.Capacity is null ||
            ammo.Count >= ammo.Capacity)
            return;

        if (slot.NextRecharge != TimeSpan.Zero && curTime < slot.NextRecharge)
            return;

        if (!_gun.UpdateBasicEntityAmmoCount((gun.Owner, ammo), ammo.Count.Value + 1))
            return;

        slot.Charges--;
        slot.NextRecharge = curTime + TimeSpan.FromSeconds(slot.RechargeSeconds);
    }

    private bool IsStillOwned(EntityUid item, EntityUid owner)
    {
        if (_hands.IsHolding(owner, item))
            return true;

        return _container.TryGetContainingContainer(item, out var container) && container.Owner == owner;
    }

    private void PurgeVirtualItems(Entity<FishNpcVirtualStorageComponent> ent)
    {
        _allowVirtualMove = true;
        try
        {
            if (_container.TryGetContainer(ent, FishNpcVirtualStorageComponent.ContainerId, out var container))
            {
                var contained = new List<EntityUid>(container.ContainedEntities);
                foreach (var item in contained)
                    QueueDel(item);
            }
        }
        finally
        {
            _allowVirtualMove = false;
        }

        foreach (var slot in ent.Comp.Slots)
        {
            if (slot.Spawned is { } spawned && Exists(spawned))
                QueueDel(spawned);
            slot.Spawned = null;
        }
    }

    private bool HasPayloadAction(EntityUid uid, bool smoke)
    {
        foreach (var action in _actions.GetActions(uid))
        {
            if (!_metaQuery.TryComp(action, out var meta) || meta.EntityPrototype is not { } proto)
                continue;

            if (IsPayloadAction(proto.ID, smoke))
                return true;
        }

        return false;
    }

    private static bool IsPayloadAction(string prototypeId, bool smoke)
    {
        if (smoke)
            return prototypeId.Contains("Smoke", StringComparison.OrdinalIgnoreCase);

        return prototypeId.Contains("Grenade", StringComparison.OrdinalIgnoreCase) &&
               !prototypeId.Contains("Smoke", StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureDefaultSlots(FishNpcVirtualStorageComponent storage)
    {
        if (storage.Slots.Count > 0)
            return;

        storage.Slots.Add(new FishNpcVirtualSlot
        {
            Kind = FishNpcVirtualItemKind.Ammo,
            MaxCharges = 12,
            RechargeSeconds = 3f,
        });
        storage.Slots.Add(new FishNpcVirtualSlot
        {
            Kind = FishNpcVirtualItemKind.Grenade,
            Projectile = "BulletGrenadeShrapnel",
            MaxCharges = 1,
            RechargeSeconds = 180f,
        });
        storage.Slots.Add(new FishNpcVirtualSlot
        {
            Kind = FishNpcVirtualItemKind.Smoke,
            Projectile = "BulletSmokeGrenadeQuick",
            MaxCharges = 1,
            RechargeSeconds = 120f,
        });
        storage.Slots.Add(new FishNpcVirtualSlot
        {
            Kind = FishNpcVirtualItemKind.Medical,
            Item = "Gauze1",
            MaxCharges = 2,
            RechargeSeconds = 25f,
        });
        storage.Slots.Add(new FishNpcVirtualSlot
        {
            Kind = FishNpcVirtualItemKind.Shield,
            Item = "RiotShield",
            MaxCharges = 1,
            RechargeSeconds = 40f,
        });
        storage.Slots.Add(new FishNpcVirtualSlot
        {
            Kind = FishNpcVirtualItemKind.Bola,
            Item = "Bola",
            MaxCharges = 1,
            RechargeSeconds = 35f,
        });
        storage.Slots.Add(new FishNpcVirtualSlot
        {
            Kind = FishNpcVirtualItemKind.Stun,
            Item = "Stunbaton",
            MaxCharges = 1,
            RechargeSeconds = 20f,
        });
    }
}
