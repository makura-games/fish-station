using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Fish.NPC;
using Content.Shared._Sunrise.Mech;
using Content.Shared._Sunrise.Storyteller;
using Content.Shared.Chat;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Flash.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Trigger.Systems;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Actions;
using Content.Shared.Blocking;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Fish.NPC;

/// <summary>
/// Мозг враждебных NPC: отряды, слух, CQB/CQC, укрытия, манёвр и связь между группами.
/// </summary>
public sealed partial class FishNpcBrainSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private FishNpcVirtualStorageSystem _virtualStorage = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private BlockingSystem _blocking = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageQuery = default!;
    [Dependency] private EntityQuery<FishNpcBrainComponent> _brainQuery = default!;
    [Dependency] private EntityQuery<NpcFactionMemberComponent> _factionQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    private readonly Dictionary<int, FishNpcSquad> _squads = new();
    private readonly HashSet<EntityUid> _nearby = new();
    private readonly List<(EntityUid Uid, float Score)> _targetCandidates = new();
    private readonly HashSet<EntityUid> _targetSeen = new();
    private readonly Dictionary<(EntityUid Listener, EntityUid Gun), TimeSpan> _heardLastFire = new();
    private readonly List<(EntityUid Listener, EntityUid Gun)> _heardLastFireRemove = new();
    private readonly Dictionary<(MapId Map, string Faction), int> _factionCounts = new();
    private int _nextSquadId = 1;
    private TimeSpan _nextSquadTick;

    private const float ThinkInterval = 5f;
    private const float GearCheckInterval = 5f;
    private const float HearInterval = 0.4f;
    private const int MaxTargetLosChecks = 12;
    private const float BlindMemorySeconds = 8f;
    private const CollisionGroup CoverMask =
        CollisionGroup.Impassable | CollisionGroup.BulletImpassable | CollisionGroup.Opaque;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishNpcBrainComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<FishNpcBrainComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<FishNpcBrainComponent, DamageDealtEvent>(OnDamaged);
        SubscribeLocalEvent<FishNpcBrainComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<GunComponent, ComponentShutdown>(OnGunShutdown);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<SunriseExplosionEvent>(OnExplosion);
    }

    private void OnMapInit(Entity<FishNpcBrainComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.DisableHtn && TryComp<HTNComponent>(ent, out var htn) && htn.Enabled)
        {
            _htn.SetHTNEnabled((ent.Owner, htn), false);
            ent.Comp.RestoreHtn = true;
        }

        EnableTraversal(ent.Owner);
        EnsureComp<FishNpcVirtualStorageComponent>(ent.Owner);
        ResolveHeavyDoctrine(ent.Owner, ent.Comp);
        ResolveFactionStyle(ent.Owner, ent.Comp);
        ent.Comp.NextThink = _timing.CurTime;
    }

    private void OnShutdown(Entity<FishNpcBrainComponent> ent, ref ComponentShutdown args)
    {
        LeaveSquad(ent.Owner, ent.Comp);
        ClearCombat(ent.Owner);
        _steering.Unregister(ent.Owner);
        ForgetHeardShots(ent.Owner);

        // Поднятый щит якорит NPC, поэтому его нужно опустить до возврата HTN.
        if (!TerminatingOrDeleted(ent.Owner))
        {
            LowerShields(ent.Owner, spendVirtualCharge: false);
            StowAllVirtualGear(ent.Owner);
        }

        // Снятие мозга возвращает старый планировщик, если именно мозг его выключил.
        if (ent.Comp.RestoreHtn && !TerminatingOrDeleted(ent.Owner) && TryComp<HTNComponent>(ent, out var htn))
            _htn.SetHTNEnabled((ent.Owner, htn), true);
    }

    private void OnMobStateChanged(Entity<FishNpcBrainComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        ClearCombat(ent.Owner);
        LeaveSquad(ent.Owner, ent.Comp);
    }

    private void OnDamaged(Entity<FishNpcBrainComponent> ent, ref DamageDealtEvent args)
    {
        if (args.Damage.GetTotal() <= 0)
            return;

        ent.Comp.LastDamagedAt = _timing.CurTime;
        RememberThreat(ent.Comp, _timing.CurTime);
        WakeIfNeeded(ent.Owner);

        if (args.Origin is not { } origin || !Exists(origin))
            return;

        var attacker = ResolveAttacker(origin);
        RememberAttacker(ent.Comp, attacker, _timing.CurTime);
        // Урон должен сразу пересобрать режим, не дожидаясь следующего пятисекундного шага.
        ent.Comp.NextThink = _timing.CurTime;
        if (_xformQuery.TryComp(attacker, out var attackerXform))
            ent.Comp.ThreatCoordinates = AnchorPoint(ent.Owner, _transform.GetMapCoordinates(attackerXform));

        ShareThreat(ent.Comp, attacker);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Общий выключатель NPC должен останавливать и новый мозг.
        if (!_npc.Enabled)
            return;

        var curTime = _timing.CurTime;
        if (curTime >= _nextSquadTick)
        {
            _nextSquadTick = curTime + TimeSpan.FromSeconds(1);
            RebuildSquads();
            UpdateSquadOrders(curTime);
        }

        var query = EntityQueryEnumerator<FishNpcBrainComponent, ActiveNPCComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var brain, out _, out var xform))
        {
            if (_mobStateQuery.TryComp(uid, out var mobState) && mobState.CurrentState != MobState.Alive)
            {
                ClearCombat(uid);
                LeaveSquad(uid, brain);
                continue;
            }

            // Выстрел слышен только 0,6 с, поэтому слух нельзя откладывать до пятисекундного Think.
            if (curTime >= brain.NextHear)
            {
                brain.NextHear = curTime + TimeSpan.FromSeconds(HearInterval);
                ListenForGunfire(uid, brain, xform, curTime);
            }

            if (curTime >= brain.NextThink)
            {
                brain.NextThink = curTime + TimeSpan.FromSeconds(ThinkInterval);
                Think(uid, brain, xform, curTime);
            }

            Execute(uid, brain, xform, frameTime, curTime);
        }
    }

    private void Think(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, TimeSpan curTime)
    {
        ResolveHeavyDoctrine(uid, brain);
        ResolveFactionStyle(uid, brain);
        ListenForMovement(uid, brain, xform, curTime);
        ExpireThreatMemory(brain, curTime);
        RefreshTarget(uid, brain, xform);
        TryUseBossActions(uid, brain);

        var health = GetHealthFraction(uid);
        var hasLos = brain.Target != null && HasLos(uid, brain.Target.Value);
        var memory = HasThreatMemory(brain, curTime);
        var wounded = health <= GetRetreatFraction(brain);

        if (brain.Target != null && hasLos && _xformQuery.TryComp(brain.Target.Value, out var targetXform))
        {
            brain.ThreatCoordinates = AnchorPoint(uid, _transform.GetMapCoordinates(targetXform));
            RememberThreat(brain, curTime);
            ShareThreat(brain, brain.Target);
        }

        var next = ChooseMode(uid, brain, xform, wounded, hasLos, memory, curTime);
        if (next != brain.Mode)
            SetMode(uid, brain, next);
    }

    private FishNpcMode ChooseMode(
        EntityUid uid,
        FishNpcBrainComponent brain,
        TransformComponent xform,
        bool wounded,
        bool hasLos,
        bool memory,
        TimeSpan curTime)
    {
        if (IsImpaired(uid))
            return FishNpcMode.Recover;

        if (wounded && brain.ThreatCoordinates != null)
            return FishNpcMode.RetreatRegen;

        if (brain.Role == FishNpcSquadRole.Messenger &&
            _squads.TryGetValue(brain.SquadId, out var messengerSquad) &&
            messengerSquad.Messenger == uid)
            return FishNpcMode.Messenger;

        if (brain.OrderedMode is { } ordered && curTime < brain.OrderUntil)
            return ordered;

        if (_squads.TryGetValue(brain.SquadId, out var retreatSquad) && retreatSquad.Retreating && brain.ThreatCoordinates != null)
            return brain.Role is FishNpcSquadRole.Support or FishNpcSquadRole.Leader ? FishNpcMode.Suppress : FishNpcMode.SquadRetreat;

        // Без угрозы медика не уводим в переноску: иначе он так и не начинает лечение.
        if (brain.ThreatCoordinates != null &&
            (brain.Role is FishNpcSquadRole.Medic or FishNpcSquadRole.Rear) &&
            !wounded &&
            TryFindDragTarget(uid, brain, out var dragged))
        {
            brain.HealTarget = dragged;
            return FishNpcMode.Drag;
        }

        if (brain.Role == FishNpcSquadRole.Medic && !wounded && TryFindTreatableAlly(uid, brain, out var patient))
        {
            brain.HealTarget = patient;
            return FishNpcMode.Medic;
        }

        if (NeedsReload(uid))
            return FishNpcMode.Reload;

        if (brain.Doctrine == FishNpcDoctrine.Heavy)
            return ChooseHeavyMode(uid, brain, hasLos, memory);

        if (_squads.TryGetValue(brain.SquadId, out var squad) && squad.CoveringWounded && brain.ThreatCoordinates != null)
            return hasLos ? FishNpcMode.Suppress : FishNpcMode.BlindSuppress;

        if (squad != null && squad.Alerted && brain.Target == null && !memory)
        {
            if (brain.Role is FishNpcSquadRole.Support or FishNpcSquadRole.Leader)
                return FishNpcMode.HoldChoke;
            return FishNpcMode.Search;
        }

        if (ShouldBreach(uid, brain, xform))
            return FishNpcMode.Breach;

        if (brain.Target != null && hasLos)
        {
            var dist = GetDistance(uid, brain.Target.Value, xform) ?? 99f;
            if (dist <= brain.CqcRange)
                return FishNpcMode.CqcMelee;
            if (IsNarrowPassage(xform) && brain.Role is FishNpcSquadRole.Support or FishNpcSquadRole.Leader)
                return FishNpcMode.HoldChoke;
            if (ShouldFlank(uid, brain, squad))
                return FishNpcMode.Flank;
            if (dist <= brain.CqbRange)
                return brain.Role == FishNpcSquadRole.Assault ? FishNpcMode.Assault : FishNpcMode.CqbAdvance;

            // Нож и пустой гранатомёт не держат дальнее подавление: боец сближается.
            if (!CanFightAtRange(uid))
                return brain.Role == FishNpcSquadRole.Assault ? FishNpcMode.Assault : FishNpcMode.CqbAdvance;

            return FishNpcMode.Suppress;
        }

        if (memory && brain.ThreatCoordinates != null)
        {
            if (ShouldPeek(uid, brain, xform))
                return FishNpcMode.Peek;
            return FishNpcMode.BlindSuppress;
        }

        if (brain.ThreatCoordinates != null)
            return FishNpcMode.Search;

        if (IsLoneSurvivor(brain) && FindRegroupPoint(uid, brain) != null)
            return FishNpcMode.Regroup;

        if (brain.SquadId == 0)
            return FishNpcMode.FormSquad;

        return FishNpcMode.Patrol;
    }

    private FishNpcMode ChooseHeavyMode(EntityUid uid, FishNpcBrainComponent brain, bool hasLos, bool memory)
    {
        if (brain.Target != null && hasLos)
        {
            // Тяжёлый корпус без рабочего дальнего оружия тоже сближается, а не стоит в подавлении.
            if (!CanFightAtRange(uid))
                return FishNpcMode.CqbAdvance;

            return FishNpcMode.Suppress;
        }

        if (memory && brain.ThreatCoordinates != null)
            return FishNpcMode.BlindSuppress;

        if (brain.Role is FishNpcSquadRole.Support or FishNpcSquadRole.Leader)
            return FishNpcMode.HoldChoke;

        return brain.ThreatCoordinates != null ? FishNpcMode.Search : FishNpcMode.Idle;
    }

    private void SetMode(EntityUid uid, FishNpcBrainComponent brain, FishNpcMode mode)
    {
        if (IsFireMode(brain.Mode))
            ClearCombat(uid);

        brain.Mode = mode;
        SpeakAction(uid, brain, mode);

        if (mode is not (FishNpcMode.Suppress or FishNpcMode.HoldChoke))
            LowerShields(uid);
    }

    private void SetRole(EntityUid uid, FishNpcBrainComponent brain, FishNpcSquadRole role)
    {
        if (brain.Role == role)
            return;

        brain.Role = role;
    }

    private bool CanFightAtRange(EntityUid uid)
    {
        return _gun.TryGetGun(uid, out _) && GetAmmoCount(uid) > 0;
    }

    /// <summary>
    /// Точка на гриде или карте не едет вместе с NPC, в отличие от координат относительно бойца.
    /// </summary>
    private EntityCoordinates AnchorPoint(EntityUid uid, MapCoordinates map)
    {
        if (_xformQuery.TryComp(uid, out var xform) &&
            xform.GridUid is { } grid &&
            _xformQuery.TryComp(grid, out var gridXform) &&
            gridXform.MapID == map.MapId)
        {
            return _transform.ToCoordinates(grid, map);
        }

        return _transform.ToCoordinates(map);
    }

    private void Execute(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, float frameTime, TimeSpan curTime)
    {
        if (curTime >= brain.NextGearCheck)
        {
            brain.NextGearCheck = curTime + TimeSpan.FromSeconds(GearCheckInterval);
            TryReadyShield(uid, brain);
            StowUnusedVirtualGear(uid, brain);
            if (IsFireMode(brain.Mode) || brain.Mode == FishNpcMode.CqcMelee)
                TryUseUtilityGear(uid, brain, curTime);

            // Suppress и HoldChoke держат дальнюю дистанцию, а старый путь гранат для мозга закрыт.
            if (brain.Mode is FishNpcMode.Suppress or FishNpcMode.HoldChoke)
                TryThrowGrenade(uid, brain, preferSmoke: brain.FactionStyle != FishNpcFactionStyle.Pirate, curTime);
        }

        EnsureCombatHandFree(uid);

        switch (brain.Mode)
        {
            case FishNpcMode.Idle:
            case FishNpcMode.FormSquad:
                _steering.Unregister(uid);
                ClearCombat(uid);
                break;

            case FishNpcMode.Hunt:
            case FishNpcMode.Search:
                ClearCombat(uid);
                MoveToThreatOrTarget(uid, brain);
                break;

            case FishNpcMode.TakeCover:
            case FishNpcMode.Suppress:
                ExecuteCoverFire(uid, brain, xform, curTime, requireLos: true);
                break;

            case FishNpcMode.BlindSuppress:
                ExecuteCoverFire(uid, brain, xform, curTime, requireLos: false);
                break;

            case FishNpcMode.CqbAdvance:
            case FishNpcMode.Assault:
                ExecuteCqb(uid, brain, xform, curTime);
                break;

            case FishNpcMode.CqcMelee:
                ExecuteCqc(uid, brain, curTime);
                break;

            case FishNpcMode.RetreatRegen:
                ExecuteRetreat(uid, brain, xform, curTime);
                break;

            case FishNpcMode.HoldChoke:
                ExecuteHold(uid, brain, xform, curTime);
                break;

            case FishNpcMode.Messenger:
                ExecuteMessenger(uid, brain, xform);
                break;

            case FishNpcMode.Reinforce:
                ExecuteReinforce(uid, brain, curTime);
                break;

            case FishNpcMode.Flank:
                ExecuteFlank(uid, brain, xform, curTime);
                break;

            case FishNpcMode.Reload:
                ExecuteReload(uid, brain, xform, curTime);
                break;

            case FishNpcMode.Peek:
                ExecutePeek(uid, brain, xform, curTime);
                break;

            case FishNpcMode.Medic:
                ExecuteMedic(uid, brain, curTime);
                break;

            case FishNpcMode.Regroup:
                ExecuteRegroup(uid, brain, xform);
                break;

            case FishNpcMode.Breach:
                ExecuteBreach(uid, brain, xform, curTime);
                break;

            case FishNpcMode.SquadRetreat:
                ExecuteSquadRetreat(uid, brain, xform, curTime);
                break;

            case FishNpcMode.Patrol:
                ExecutePatrol(uid, brain, xform, curTime);
                break;

            case FishNpcMode.Recover:
                ExecuteRecover(uid, brain, xform);
                break;

            case FishNpcMode.Drag:
                ExecuteDrag(uid, brain, xform);
                break;
        }
    }

    private static bool IsFireMode(FishNpcMode mode)
    {
        return mode is FishNpcMode.Suppress or FishNpcMode.CqbAdvance or FishNpcMode.CqcMelee
            or FishNpcMode.BlindSuppress or FishNpcMode.Flank or FishNpcMode.Peek
            or FishNpcMode.Assault or FishNpcMode.HoldChoke or FishNpcMode.Breach
            or FishNpcMode.SquadRetreat;
    }

    private void ResolveHeavyDoctrine(EntityUid uid, FishNpcBrainComponent brain)
    {
        if (brain.HeavyDoctrineResolved)
            return;

        brain.HeavyDoctrineResolved = true;
        if (HasComp<MechVulnerableToEMPComponent>(uid))
        {
            brain.Doctrine = FishNpcDoctrine.Heavy;
            return;
        }

        if (_metaQuery.TryComp(uid, out var meta) && meta.EntityPrototype is { } proto)
        {
            if (proto.ID.Contains("Boss", StringComparison.Ordinal) || proto.ID.Contains("Mech", StringComparison.Ordinal))
                brain.Doctrine = FishNpcDoctrine.Heavy;
        }
    }

    private static void RememberThreat(FishNpcBrainComponent brain, TimeSpan curTime)
    {
        brain.ThreatMemoryUntil = curTime + TimeSpan.FromSeconds(brain.ThreatMemorySeconds);
    }

    private static bool HasThreatMemory(FishNpcBrainComponent brain, TimeSpan curTime)
    {
        return curTime < brain.ThreatMemoryUntil || curTime - brain.LastDamagedAt < TimeSpan.FromSeconds(BlindMemorySeconds);
    }

    private static void ExpireThreatMemory(FishNpcBrainComponent brain, TimeSpan curTime)
    {
        // Скрытый атакующий не должен оставаться исключением без LOS после срока памяти.
        if (brain.LastAttacker != null &&
            curTime - brain.LastAttackerAt > TimeSpan.FromSeconds(brain.ThreatMemorySeconds))
        {
            brain.LastAttacker = null;
        }

        if (brain.Target != null || HasThreatMemory(brain, curTime))
            return;

        brain.ThreatCoordinates = null;
    }

    private void ShareThreat(FishNpcBrainComponent brain, EntityUid? threat)
    {
        if (!_squads.TryGetValue(brain.SquadId, out var squad) || brain.ThreatCoordinates is not { } coords)
            return;

        squad.ThreatCoordinates = coords;
        squad.ThreatEntity = threat;
        squad.ThreatMemoryUntil = brain.ThreatMemoryUntil;
        squad.Alerted = true;
    }
}
