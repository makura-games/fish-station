using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Pathfinding;
using Content.Server.NPC.Systems;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Fish.NPC;
using Content.Shared.Chat;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Timing;

namespace Content.Server._Fish.NPC;

/// <summary>
/// Мозг враждебных NPC: отряды, CQB/CQC, укрытия, слепое подавление и связь между группами.
/// </summary>
public sealed partial class FishNpcBrainSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private HTNSystem _htn = default!;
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

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageQuery = default!;
    [Dependency] private EntityQuery<FishNpcBrainComponent> _brainQuery = default!;
    [Dependency] private EntityQuery<NpcFactionMemberComponent> _factionQuery = default!;

    private readonly Dictionary<int, FishNpcSquad> _squads = new();
    private readonly HashSet<EntityUid> _nearby = new();
    private int _nextSquadId = 1;
    private TimeSpan _nextSquadTick;

    private const float ThinkInterval = 0.2f;
    private const float BlindMemorySeconds = 8f;
    private const CollisionGroup CoverMask =
        CollisionGroup.Impassable | CollisionGroup.BulletImpassable | CollisionGroup.Opaque;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishNpcBrainComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<FishNpcBrainComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<FishNpcBrainComponent, DamageDealtEvent>(OnDamaged);
    }

    private void OnMapInit(Entity<FishNpcBrainComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.DisableHtn && TryComp<HTNComponent>(ent, out var htn))
            _htn.SetHTNEnabled((ent.Owner, htn), false);

        EnableTraversal(ent.Owner);
        ent.Comp.NextThink = _timing.CurTime;
    }

    private void OnShutdown(Entity<FishNpcBrainComponent> ent, ref ComponentShutdown args)
    {
        LeaveSquad(ent.Owner, ent.Comp);
        ClearCombat(ent.Owner);
        _steering.Unregister(ent.Owner);
    }

    private void OnDamaged(Entity<FishNpcBrainComponent> ent, ref DamageDealtEvent args)
    {
        if (args.Damage.GetTotal() <= 0)
            return;

        ent.Comp.LastDamagedAt = _timing.CurTime;
        if (args.Origin is not { } origin || !Exists(origin))
            return;

        var attacker = ResolveAttacker(origin);
        ent.Comp.LastAttacker = attacker;
        if (_xformQuery.TryComp(attacker, out var attackerXform))
            ent.Comp.ThreatCoordinates = attackerXform.Coordinates;

        if (_squads.TryGetValue(ent.Comp.SquadId, out var squad) && ent.Comp.ThreatCoordinates is { } threat)
        {
            squad.ThreatCoordinates = threat;
            squad.ThreatEntity = attacker;
            squad.Alerted = true;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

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
                continue;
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
        RefreshTarget(uid, brain, xform);
        var health = GetHealthFraction(uid);
        var hasLos = brain.Target != null && HasLos(uid, brain.Target.Value);
        var recentlyShot = curTime - brain.LastDamagedAt < TimeSpan.FromSeconds(BlindMemorySeconds);
        var wounded = health <= brain.RetreatHealthFraction;

        if (brain.Target != null && hasLos && _xformQuery.TryComp(brain.Target.Value, out var targetXform))
            brain.ThreatCoordinates = targetXform.Coordinates;

        var next = ChooseMode(uid, brain, xform, wounded, hasLos, recentlyShot);
        if (next != brain.Mode)
            SetMode(uid, brain, next);
    }

    private FishNpcMode ChooseMode(
        EntityUid uid,
        FishNpcBrainComponent brain,
        TransformComponent xform,
        bool wounded,
        bool hasLos,
        bool recentlyShot)
    {
        if (brain.Role == FishNpcSquadRole.Messenger && brain.Mode == FishNpcMode.Messenger)
            return FishNpcMode.Messenger;

        if (wounded && brain.ThreatCoordinates != null)
        {
            brain.Role = FishNpcSquadRole.Rear;
            return FishNpcMode.RetreatRegen;
        }

        if (_squads.TryGetValue(brain.SquadId, out var squad) && squad.Alerted && brain.Target == null && !recentlyShot)
            return brain.Role == FishNpcSquadRole.Support ? FishNpcMode.HoldChoke : FishNpcMode.Search;

        if (brain.Target != null && hasLos)
        {
            var dist = GetDistance(uid, brain.Target.Value, xform) ?? 99f;
            if (dist <= brain.CqcRange)
                return FishNpcMode.CqcMelee;
            if (dist <= brain.CqbRange)
                return FishNpcMode.CqbAdvance;
            return FishNpcMode.Suppress;
        }

        if (recentlyShot && brain.ThreatCoordinates != null)
            return FishNpcMode.BlindSuppress;

        if (brain.ThreatCoordinates != null)
            return FishNpcMode.Search;

        if (brain.SquadId == 0)
            return FishNpcMode.FormSquad;

        return FishNpcMode.Idle;
    }

    private void SetMode(EntityUid uid, FishNpcBrainComponent brain, FishNpcMode mode)
    {
        if (brain.Mode is FishNpcMode.Suppress or FishNpcMode.CqbAdvance or FishNpcMode.CqcMelee or FishNpcMode.BlindSuppress)
            ClearCombat(uid);

        brain.Mode = mode;
        Dirty(uid, brain);
        SpeakAction(uid, brain, mode);
    }

    private void Execute(EntityUid uid, FishNpcBrainComponent brain, TransformComponent xform, float frameTime, TimeSpan curTime)
    {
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
                ExecuteCqb(uid, brain, xform, curTime);
                break;

            case FishNpcMode.CqcMelee:
                ExecuteCqc(uid, brain);
                break;

            case FishNpcMode.RetreatRegen:
                ExecuteRetreat(uid, brain, xform);
                break;

            case FishNpcMode.HoldChoke:
                ExecuteHold(uid, brain, xform, curTime);
                break;

            case FishNpcMode.Messenger:
                ExecuteMessenger(uid, brain, xform);
                break;

            case FishNpcMode.Reinforce:
                ExecuteReinforce(uid, brain);
                break;
        }
    }
}
