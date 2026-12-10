using System.Collections.Generic;
using Content.Server.Antag;
using Content.Server.Chat.Managers;
using Content.Server.Mind;
using Content.Shared._Fish.Antag;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._Fish.Antag;

public sealed partial class FishAntagRulesServerSystem : SharedFishAntagRulesSystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private ISharedPlayerManager _player = default!;

    private readonly Dictionary<EntityUid, (ICommonSession Session, HashSet<string> Rules)> _shownRules = new();
    private readonly Dictionary<EntityUid, ICommonSession> _pendingRules = new();
    private readonly List<(EntityUid MindId, ICommonSession Session)> _pendingBuffer = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AfterAntagEntitySelectedEvent>(OnAntagSelected);
        SubscribeLocalEvent<RoleAddedEvent>(OnRoleAdded);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<RoleRemovedEvent>(OnRoleRemoved);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_pendingRules.Count == 0)
            return;

        _pendingBuffer.Clear();
        foreach (var (mindId, session) in _pendingRules)
        {
            _pendingBuffer.Add((mindId, session));
        }
        _pendingRules.Clear();

        foreach (var (mindId, session) in _pendingBuffer)
        {
            if (!Deleted(mindId) && TryComp<MindComponent>(mindId, out var mind))
                ShowNewRules(mindId, mind, session);
        }
        _pendingBuffer.Clear();
    }

    /// <summary>
    /// Ставит в очередь показ правил антагониста после его выбора для игрока.
    /// </summary>
    private void OnAntagSelected(ref AfterAntagEntitySelectedEvent args)
    {
        if (args.Session is not { } session || !_mind.TryGetMind(session, out var mindId, out _))
            return;

        _pendingRules[mindId] = session;
    }

    /// <summary>
    /// Ставит в очередь показ правил, когда игрок получает новую роль.
    /// </summary>
    private void OnRoleAdded(RoleAddedEvent args)
    {
        if (args.Mind.UserId is not { } userId || !_player.TryGetSessionById(userId, out var session))
            return;

        _pendingRules[args.MindId] = session;
    }

    /// <summary>
    /// Ставит в очередь повторный показ правил после подключения игрока к разуму.
    /// </summary>
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (!_mind.TryGetMind(args.Player, out var mindId, out _))
            return;

        _pendingRules[mindId] = args.Player;
    }

    /// <summary>
    /// Удаляет учёт правил для ролей, которых больше нет у разума.
    /// </summary>
    private void OnRoleRemoved(RoleRemovedEvent args)
    {
        if (!_shownRules.TryGetValue(args.MindId, out var shownRules))
            return;

        shownRules.Rules.IntersectWith(GetMindRuleIds(args.Mind));
        if (shownRules.Rules.Count == 0)
            _shownRules.Remove(args.MindId);
    }

    /// <summary>
    /// Очищает учёт правил при перезапуске раунда.
    /// </summary>
    private void OnRoundRestartCleanup(RoundRestartCleanupEvent args)
    {
        _pendingRules.Clear();
        _pendingBuffer.Clear();
        _shownRules.Clear();
    }

    /// <summary>
    /// Отправляет текущей сессии ещё не показанные правила ролей разума.
    /// </summary>
    private void ShowNewRules(EntityUid mindId, MindComponent mind, ICommonSession session)
    {
        if (session.Status is SessionStatus.Disconnected or SessionStatus.Zombie)
            return;

        var rules = GetMindRuleIds(mind);
        if (rules.Count == 0)
            return;

        if (!_shownRules.TryGetValue(mindId, out var shownRules) || !ReferenceEquals(shownRules.Session, session))
        {
            shownRules = (session, new HashSet<string>());
            _shownRules[mindId] = shownRules;
        }

        var hasNewRules = false;
        var chatMessages = new List<string>();
        foreach (var rule in rules)
        {
            if (!shownRules.Rules.Add(rule))
                continue;

            hasNewRules = true;

            var text = Loc.GetString(rule);
            if (!string.IsNullOrWhiteSpace(text))
                chatMessages.Add(text);
        }

        if (!hasNewRules)
            return;

        RaiseNetworkEvent(new FishAntagRulesEvent([.. rules]), session);

        if (chatMessages.Count > 0)
            _chat.DispatchServerMessage(session, string.Join("\n\n", chatMessages));
    }
}
