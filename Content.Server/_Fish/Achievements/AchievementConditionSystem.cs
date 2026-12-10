using System.Linq;
using Content.Server.KillTracking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Shared._Fish.Achievements;
using Content.Shared._Sunrise.Storyteller;
using Content.Shared.Construction;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles;
using Content.Shared.Slippery;
using Content.Shared.Tag;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Fish.Achievements;

/// <summary>
/// Event-driven handlers. Один gameplay-event → один EventKey → без duplicate progress.
/// </summary>
public sealed partial class AchievementConditionSystem : EntitySystem
{
    [Dependency] private AchievementManager _achievements = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ProtoId<TagPrototype> MouseTag = "Mouse";
    private static readonly ProtoId<TagPrototype> HamsterTag = "Hamster";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawn);
        SubscribeLocalEvent<RoundEndMessageEvent>(OnRoundEnd);
        SubscribeLocalEvent<SlipEvent>(OnSlip);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<KillReportedEvent>(OnKillReported);
        // Не ActorComponent: RT допускает одну directed-подписку на (comp, event), Actor уже занят StatsBoard.
        SubscribeLocalEvent<AchievementTrackedComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<AchievementTrackedComponent, ItemConstructionCreated>(OnCrafted);
        SubscribeLocalEvent<AchievementTrackedComponent, DidEquipEvent>(OnEquipped);
        SubscribeLocalEvent<AchievementTrackedComponent, UserInteractHandEvent>(OnUserInteractHand);
        SubscribeLocalEvent<GameRuleStartedEvent>(OnGameRuleStarted);
        // Broadcast: directed EmergencyShuttleComponent+FTLCompleted уже занят EmergencyShuttleSystem.
        SubscribeLocalEvent<FTLCompletedEvent>(OnEmergencyShuttleArrived);
        SubscribeLocalEvent<SunriseExplosionEvent>(OnExplosion);

        InitializeExtended();
        InitializeMedical();
        InitializeExploration();
        InitializeFun();
    }

    partial void InitializeExtended();
    partial void InitializeMedical();
    partial void InitializeExploration();
    partial void InitializeFun();
    partial void ClearExplorationRoundState();
    partial void ClearFunRoundState();

    /// <summary>Последний источник урона по жертве — для kill+weapon фильтра.</summary>
    private readonly Dictionary<EntityUid, string?> _lastDamageWeaponProto = new();

    /// <summary>События станции, произошедшие за раунд — выдаются выжившим в конце раунда.</summary>
    private readonly HashSet<string> _occurredRoundEvents = new();

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _achievements.OnRoundStarting();
        _lastDamageWeaponProto.Clear();
        _occurredRoundEvents.Clear();
        ClearExplorationRoundState();
        ClearFunRoundState();
    }

    private void OnPlayerSpawn(PlayerSpawnCompleteEvent ev)
    {
        EnsureComp<AchievementTrackedComponent>(ev.Mob);
        _achievements.MarkRoundPresence(ev.Player);

        if (ev.LateJoin && !string.IsNullOrEmpty(ev.JobId))
        {
            var contributions = new List<PendingAchievementContribution>(2)
            {
                new(
                    ev.Player,
                    AchievementConditionKeys.FirstLateJoin,
                    new AchievementTriggerContext(EventKey: $"latejoin:{ev.Player.UserId}:{ev.JoinOrder}")),
                new(
                    ev.Player,
                    AchievementConditionKeys.JobPlay,
                    new AchievementTriggerContext(
                        JobId: ev.JobId,
                        EventKey: $"job:{ev.Player.UserId}:{ev.JobId}")),
            };
            _ = ContributeBatchSafeAsync(contributions, nameof(OnPlayerSpawn));
            return;
        }

        if (ev.LateJoin)
        {
            _ = ContributeSafeAsync(
                ev.Player,
                AchievementConditionKeys.FirstLateJoin,
                new AchievementTriggerContext(EventKey: $"latejoin:{ev.Player.UserId}:{ev.JoinOrder}"),
                nameof(OnPlayerSpawn));
            return;
        }

        if (!string.IsNullOrEmpty(ev.JobId))
        {
            _ = ContributeSafeAsync(
                ev.Player,
                AchievementConditionKeys.JobPlay,
                new AchievementTriggerContext(
                    JobId: ev.JobId,
                    EventKey: $"job:{ev.Player.UserId}:{ev.JobId}"),
                nameof(OnPlayerSpawn));
        }
    }

    private void OnRoundEnd(RoundEndMessageEvent ev)
    {
        var occurredRoundEvents = _occurredRoundEvents.ToArray();
        var contributions = new List<PendingAchievementContribution>();

        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } ent)
                continue;

            var isAlive = TryComp<MobStateComponent>(ent, out var mob) && mob.CurrentState == MobState.Alive;
            if (isAlive)
            {
                var onShuttle = IsOnEmergencyShuttle(ent);
                // Без EventKey → once-per-round на ачивку (один тик выживания за раунд).
                var ctx = new AchievementTriggerContext(
                    OnEmergencyShuttle: onShuttle,
                    RequireInRound: false); // уже PostRound

                contributions.Add(new PendingAchievementContribution(session, AchievementConditionKeys.RoundEndAlive, ctx));
                contributions.Add(new PendingAchievementContribution(session, AchievementConditionKeys.RoundSurvive, ctx));
                contributions.Add(new PendingAchievementContribution(
                    session,
                    AchievementConditionKeys.Counter,
                    new AchievementTriggerContext(
                        CounterKey: "rounds-survived",
                        OnEmergencyShuttle: onShuttle,
                        RequireInRound: false)));

                // ShuttleArrive только на FTLCompleted — иначе +2 за раунд (FTL + round-end).
                if (_mind.TryGetMind(ent, out var mindId, out _) && _roles.MindIsAntagonist(mindId))
                    contributions.Add(new PendingAchievementContribution(session, AchievementConditionKeys.AntagWin, ctx));
            }

            // События станции выдаются в конце раунда всем участникам (и живым, и погибшим в ходе событий).
            foreach (var ruleId in occurredRoundEvents)
            {
                contributions.Add(new PendingAchievementContribution(
                    session,
                    AchievementConditionKeys.StationEvent,
                    new AchievementTriggerContext(
                        EventId: ruleId,
                        EventKey: $"event:{ruleId}:{session.UserId}:{ev.RoundId}",
                        RequireInRound: false)));
            }
        }

        CollectRoundEndObjectives(ev, contributions);

        if (contributions.Count > 0)
            _ = ContributeBatchSafeAsync(contributions, nameof(OnRoundEnd));
    }

    private bool IsOnEmergencyShuttle(EntityUid ent)
    {
        var grid = Transform(ent).GridUid;
        return grid != null && HasComp<EmergencyShuttleComponent>(grid.Value);
    }

    private void OnSlip(ref SlipEvent ev)
    {
        EnsureComp<AchievementSlippedMarkerComponent>(ev.Slipped);
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        if (!_mind.TryGetMind(args.Target, out _, out var mindComp) || mindComp.UserId is not { } userId)
            return;

        if (!_players.TryGetSessionById(userId, out var session))
            return;

        var suicide = args.Origin == args.Target;
        var netTarget = GetNetEntity(args.Target);
        var deathContext = new AchievementTriggerContext(
            IsSuicide: suicide,
            OnEmergencyShuttle: IsOnEmergencyShuttle(args.Target),
            EventKey: $"death:{netTarget}");

        var slipped = HasComp<AchievementSlippedMarkerComponent>(args.Target);
        if (slipped)
        {
            RemComp<AchievementSlippedMarkerComponent>(args.Target);
            var contributions = new List<PendingAchievementContribution>(2)
            {
                new(session, AchievementConditionKeys.Death, deathContext),
                new(
                    session,
                    AchievementConditionKeys.SlipDeath,
                    new AchievementTriggerContext(IsSuicide: suicide, EventKey: $"slipdeath:{netTarget}")),
            };
            _ = ContributeBatchSafeAsync(contributions, nameof(OnMobStateChanged));
            return;
        }

        _ = ContributeSafeAsync(session, AchievementConditionKeys.Death, deathContext, nameof(OnMobStateChanged));
    }

    private void OnKillReported(ref KillReportedEvent ev)
    {
        if (ev.Suicide || ev.Primary is not KillPlayerSource playerKill)
            return;

        if (!_players.TryGetSessionById(playerKill.PlayerId, out var session))
            return;

        if (_tags.HasTag(ev.Entity, MouseTag) || _tags.HasTag(ev.Entity, HamsterTag))
            return;

        // Godmode / admin-инструменты на киллере — не фарм.
        if (session.AttachedEntity is { } killerEnt && HasComp<GodmodeComponent>(killerEnt))
            return;

        var victimIsPlayerHumanoid = HasComp<ActorComponent>(ev.Entity) &&
                                     HasComp<HumanoidProfileComponent>(ev.Entity);

        var victimProto = GetPrototypeId(ev.Entity);
        string? verifiedTag = null;
        if (_tags.HasTag(ev.Entity, NpcBossTag))
            verifiedTag = NpcBossTag;

        _lastDamageWeaponProto.TryGetValue(ev.Entity, out var weaponProto);

        // Один kill-event на жертву; разные жертвы → разный EventKey → можно несколько за раунд.
        _ = ContributeSafeAsync(
            session,
            AchievementConditionKeys.Kill,
            new AchievementTriggerContext(
                VictimIsPlayerHumanoid: victimIsPlayerHumanoid,
                EntityPrototypeId: victimProto,
                VerifiedTag: verifiedTag,
                WeaponPrototypeId: weaponProto,
                EventKey: $"kill:{GetNetEntity(ev.Entity)}"),
            nameof(OnKillReported));
    }

    private void OnDamageChanged(EntityUid uid, AchievementTrackedComponent tracked, DamageChangedEvent args)
    {
        if (args.DamageDelta == null)
            return;

        if (!TryComp<ActorComponent>(uid, out _))
            return;

        // Heal: только чужой лекарь без godmode; EventKey на пациента+секундный bucket.
        if (!args.DamageIncreased && args.Origin is { } healer && healer != uid)
        {
            if (HasComp<GodmodeComponent>(healer))
                return;

            if (TryComp<ActorComponent>(healer, out var healerActor))
            {
                var bucket = (int)_timing.CurTime.TotalSeconds;
                _ = ContributeSafeAsync(
                    healerActor.PlayerSession,
                    AchievementConditionKeys.Heal,
                    new AchievementTriggerContext(EventKey: $"heal:{GetNetEntity(uid)}:{bucket}"),
                    nameof(OnDamageChanged));
            }
        }

        // Damage dealt: не дублируем kill (KillReported). Грубый bucket + жертва.
        if (args.DamageIncreased && args.Origin is { } attacker && attacker != uid)
        {
            if (HasComp<GodmodeComponent>(attacker))
                return;

            var originProto = GetPrototypeId(attacker);
            if (originProto != null)
                _lastDamageWeaponProto[uid] = originProto;

            if (!TryComp<ActorComponent>(attacker, out var attackerActor))
                return;

            var bucket = (int)_timing.CurTime.TotalSeconds;
            _ = ContributeSafeAsync(
                attackerActor.PlayerSession,
                AchievementConditionKeys.DamageDealt,
                new AchievementTriggerContext(
                    VictimIsPlayerHumanoid: HasComp<HumanoidProfileComponent>(uid),
                    EventKey: $"dmg:{GetNetEntity(uid)}:{GetNetEntity(attacker)}:{bucket}"),
                nameof(OnDamageChanged));
        }
    }

    private void OnCrafted(EntityUid uid, AchievementTrackedComponent tracked, ref ItemConstructionCreated args)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        _ = ContributeSafeAsync(
            actor.PlayerSession,
            AchievementConditionKeys.Craft,
            new AchievementTriggerContext(
                EntityPrototypeId: GetPrototypeId(args.Item),
                EventKey: $"craft:{GetNetEntity(args.Item)}"),
            nameof(OnCrafted));
    }

    private void OnEquipped(EntityUid uid, AchievementTrackedComponent tracked, DidEquipEvent args)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        _ = ContributeSafeAsync(
            actor.PlayerSession,
            AchievementConditionKeys.ItemPickup,
            new AchievementTriggerContext(
                EntityPrototypeId: GetPrototypeId(args.Equipment),
                EventKey: $"equip:{GetNetEntity(args.Equipment)}"),
            nameof(OnEquipped));
    }

    private void OnUserInteractHand(EntityUid uid, AchievementTrackedComponent tracked, UserInteractHandEvent args)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        var targetProto = GetPrototypeId(args.Target);
        var bucket = _timing.CurTick.Value / 10;
        _ = ContributeSafeAsync(
            actor.PlayerSession,
            AchievementConditionKeys.Interaction,
            new AchievementTriggerContext(
                EntityPrototypeId: targetProto,
                EventKey: $"interact:{GetNetEntity(args.Target)}:{bucket}"),
            nameof(OnUserInteractHand));
    }

    private void OnGameRuleStarted(ref GameRuleStartedEvent ev)
    {
        if (string.IsNullOrEmpty(ev.RuleId))
            return;

        // Фиксируем факт наступления события; ачивки за пережитые ивенты выдаются в OnRoundEnd.
        _occurredRoundEvents.Add(ev.RuleId);
    }

    private void OnEmergencyShuttleArrived(ref FTLCompletedEvent args)
    {
        var uid = args.Entity;
        if (!HasComp<EmergencyShuttleComponent>(uid))
            return;

        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } ent)
                continue;

            if (Transform(ent).GridUid != uid)
                continue;

            if (!TryComp<MobStateComponent>(ent, out var mob) || mob.CurrentState != MobState.Alive)
                continue;

            _ = ContributeSafeAsync(
                session,
                AchievementConditionKeys.ShuttleArrive,
                new AchievementTriggerContext(
                    OnEmergencyShuttle: true,
                    EventKey: $"shuttle:{session.UserId}:{GetNetEntity(uid)}"),
                nameof(OnEmergencyShuttleArrived));
        }
    }

    private void OnExplosion(SunriseExplosionEvent ev)
    {
        var radius = Math.Max(ev.AffectedTiles / 4f, 8f);
        var epicenterKey = $"{ev.Epicenter.MapId}:{ev.Epicenter.Position.X:F0}:{ev.Epicenter.Position.Y:F0}";
        var contributions = new List<PendingAchievementContribution>();
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } ent)
                continue;

            var coords = _transform.GetMapCoordinates(ent);
            if (coords.MapId != ev.Epicenter.MapId)
                continue;

            if ((coords.Position - ev.Epicenter.Position).Length() > radius)
                continue;

            contributions.Add(new PendingAchievementContribution(
                session,
                AchievementConditionKeys.Explosion,
                new AchievementTriggerContext(EventKey: $"boom:{epicenterKey}:{session.UserId}")));
        }

        if (contributions.Count > 0)
            _ = ContributeBatchSafeAsync(contributions, nameof(OnExplosion));
    }
}
