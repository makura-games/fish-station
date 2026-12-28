using Content.Server.Administration.Managers;
using Content.Shared.Database;
using Content.Shared.Instruments;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Server.Instruments;

/// <summary>
/// Fish: защита от спама управляющими сетевыми событиями музыкальных инструментов
/// (Start/Stop, SetFilteredChannel, SetMaster/ClearMaster) с ограничением 1 секунда и логированием попыток спама.
/// </summary>
public sealed partial class InstrumentSystem
{
    [Dependency] private IAdminManager _adminManager = default!;

    /// <summary>
    /// Минимальный интервал между повторными управляющими командами инструмента от одной сессии.
    /// </summary>
    internal static readonly TimeSpan FishInstrumentControlCooldown = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Максимум переключений разных каналов в секунду для одной сессии (burst для настройки нескольких дорожек в UI).
    /// </summary>
    internal const int FishMaxFilteredChannelChangesPerSecond = 4;

    /// <summary>
    /// Минимальный интервал между повторными записями в лог при непрерывном спаме, чтобы сам логгер не стал вектором DoS.
    /// </summary>
    private static readonly TimeSpan FishInstrumentSpamLogInterval = TimeSpan.FromSeconds(5);

    private readonly Dictionary<(NetUserId UserId, FishInstrumentControlAction Action), FishControlRateLimitState> _fishControlRateLimits = [];
    private readonly Dictionary<(NetUserId UserId, int Channel), FishControlRateLimitState> _fishChannelRateLimits = [];
    private readonly Dictionary<NetUserId, FishChannelBurstState> _fishChannelBursts = [];
    private readonly Dictionary<NetUserId, FishPendingInstrumentStart> _fishPendingStarts = [];
    private readonly List<NetUserId> _fishReadyPendingStarts = [];

    internal void ClearFishInstrumentControlRateLimits()
    {
        _fishControlRateLimits.Clear();
        _fishChannelRateLimits.Clear();
        _fishChannelBursts.Clear();
        _fishPendingStarts.Clear();
        _fishReadyPendingStarts.Clear();
    }

    internal void HandleFishStart(InstrumentStartMidiEvent msg, EntitySessionEventArgs args) => OnMidiStart(msg, args);

    internal void HandleFishStop(InstrumentStopMidiEvent msg, EntitySessionEventArgs args) => OnMidiStop(msg, args);

    internal void HandleFishSetFilteredChannel(InstrumentSetFilteredChannelEvent msg, EntitySessionEventArgs args) => OnMidiSetFilteredChannel(msg, args);

    internal void HandleFishSetMaster(InstrumentSetMasterEvent msg, EntitySessionEventArgs args) => OnMidiSetMaster(msg, args);

    /// <summary>
    /// Проверяет без изменения состояния, истёк ли кулдаун управляющей команды инструмента для сессии.
    /// </summary>
    internal bool CanUseFishInstrumentControl(NetUserId userId, FishInstrumentControlAction action, TimeSpan now)
    {
        return !_fishControlRateLimits.TryGetValue((userId, action), out var state)
               || now >= state.NextAllowedTime;
    }

    /// <summary>
    /// Проверяет и расходует кулдаун (1 секунда) для управляющей команды инструмента.
    /// При попытке спама чаще лимита блокирует запрос и логирует инцидент.
    /// </summary>
    internal bool TryConsumeFishInstrumentControl(
        EntitySessionEventArgs args,
        NetEntity targetNetUid,
        FishInstrumentControlAction action)
    {
        var now = _timing.RealTime;
        var userId = args.SenderSession.UserId;
        var key = (userId, action);

        if (CanUseFishInstrumentControl(userId, action, now))
        {
            _fishControlRateLimits.TryGetValue(key, out var existing);

            // Сбрасываем старый счётчик подавленных попыток после истечения окна логирования.
            if (now >= existing.NextLogTime)
                existing.SuppressedCount = 0;

            existing.NextAllowedTime = now + FishInstrumentControlCooldown;
            _fishControlRateLimits[key] = existing;
            return true;
        }

        var state = _fishControlRateLimits[key];
        state.SuppressedCount++;

        if (now >= state.NextLogTime)
        {
            var attempts = state.SuppressedCount;
            state.SuppressedCount = 0;
            state.NextLogTime = now + FishInstrumentSpamLogInterval;
            LogFishInstrumentControlSpam(args.SenderSession, targetNetUid, action, attempts);
        }

        _fishControlRateLimits[key] = state;
        return false;
    }

    /// <summary>
    /// Проверяет и расходует бюджет для переключения фильтруемых каналов:
    /// - 1-секундный кулдаун на повторное переключение одного и того же канала (невалидные каналы сведены в общий бакет -1);
    /// - общий burst-бюджет до <see cref="FishMaxFilteredChannelChangesPerSecond"/> переключений разных каналов в секунду.
    /// </summary>
    internal bool TryConsumeFishFilteredChannelControl(
        EntitySessionEventArgs args,
        NetEntity targetNetUid,
        int channel)
    {
        var now = _timing.RealTime;
        var userId = args.SenderSession.UserId;
        var bucketChannel = InstrumentMidiValidation.IsValidChannel(channel) ? channel : -1;
        var channelKey = (userId, bucketChannel);

        // 1. Повторное переключение одного и того же канала чаще 1 секунды блокируется.
        if (_fishChannelRateLimits.TryGetValue(channelKey, out var channelState) && now < channelState.NextAllowedTime)
        {
            channelState.SuppressedCount++;
            if (now >= channelState.NextLogTime)
            {
                var attempts = channelState.SuppressedCount;
                channelState.SuppressedCount = 0;
                channelState.NextLogTime = now + FishInstrumentSpamLogInterval;
                LogFishInstrumentControlSpam(args.SenderSession, targetNetUid, FishInstrumentControlAction.SetFilteredChannel, attempts);
            }

            _fishChannelRateLimits[channelKey] = channelState;
            return false;
        }

        // 2. Общий burst-бюджет на сессию (защита от перебора всех 16 каналов за тик).
        if (!_fishChannelBursts.TryGetValue(userId, out var burstState) || now >= burstState.WindowEnd)
        {
            if (now >= burstState.NextLogTime)
                burstState.SuppressedCount = 0;

            burstState.WindowEnd = now + FishInstrumentControlCooldown;
            burstState.Count = 0;
        }

        if (burstState.Count >= FishMaxFilteredChannelChangesPerSecond)
        {
            burstState.SuppressedCount++;
            if (now >= burstState.NextLogTime)
            {
                var attempts = burstState.SuppressedCount;
                burstState.SuppressedCount = 0;
                burstState.NextLogTime = now + FishInstrumentSpamLogInterval;
                LogFishInstrumentControlSpam(args.SenderSession, targetNetUid, FishInstrumentControlAction.SetFilteredChannel, attempts);
            }

            _fishChannelBursts[userId] = burstState;
            return false;
        }

        burstState.Count++;
        _fishChannelBursts[userId] = burstState;

        if (now >= channelState.NextLogTime)
            channelState.SuppressedCount = 0;

        channelState.NextAllowedTime = now + FishInstrumentControlCooldown;
        _fishChannelRateLimits[channelKey] = channelState;
        return true;
    }

    /// <summary>
    /// Сохраняет последний отложенный запрос Start для сессии до истечения 1-секундного окна,
    /// чтобы легитимный быстрый перезапуск или переключение инструмента не оставались без Playing=true.
    /// </summary>
    private void QueuePendingFishInstrumentStart(EntitySessionEventArgs args, NetEntity targetNetUid)
    {
        var userId = args.SenderSession.UserId;
        var applyAt = _fishControlRateLimits.TryGetValue((userId, FishInstrumentControlAction.Start), out var state)
            ? state.NextAllowedTime
            : _timing.RealTime + FishInstrumentControlCooldown;

        _fishPendingStarts[userId] = new FishPendingInstrumentStart(args.SenderSession, targetNetUid, applyAt);
    }

    private void CancelPendingFishInstrumentStart(NetUserId userId, NetEntity targetNetUid)
    {
        if (_fishPendingStarts.TryGetValue(userId, out var pending) && pending.TargetNetUid == targetNetUid)
            _fishPendingStarts.Remove(userId);
    }

    /// <summary>
    /// Применяет отложенные запросы Start после окончания кулдауна с полной повторной валидацией.
    /// </summary>
    private void ProcessPendingFishInstrumentStarts()
    {
        if (_fishPendingStarts.Count == 0)
            return;

        var now = _timing.RealTime;
        _fishReadyPendingStarts.Clear();

        foreach (var (userId, pending) in _fishPendingStarts)
        {
            if (now >= pending.ApplyAt)
                _fishReadyPendingStarts.Add(userId);
        }

        if (_fishReadyPendingStarts.Count == 0)
            return;

        foreach (var userId in _fishReadyPendingStarts)
        {
            if (!_fishPendingStarts.Remove(userId, out var pending))
                continue;

            if (!pending.Session.Channel.IsConnected)
                continue;

            var sessionArgs = new EntitySessionEventArgs(pending.Session);
            if (!TryValidateInstrumentRequest(
                    pending.TargetNetUid,
                    sessionArgs,
                    out var uid,
                    out _,
                    out var instrument,
                    requireActiveInstrument: true))
            {
                continue;
            }

            if (instrument.Playing)
                continue;

            // Обновляем окно кулдауна Start на момент фактического применения.
            var key = (userId, FishInstrumentControlAction.Start);
            _fishControlRateLimits.TryGetValue(key, out var state);
            state.NextAllowedTime = now + FishInstrumentControlCooldown;
            _fishControlRateLimits[key] = state;

            instrument.Playing = true;
            Dirty(uid, instrument);
        }

        _fishReadyPendingStarts.Clear();
    }

    private void LogFishInstrumentControlSpam(
        ICommonSession session,
        NetEntity targetNetUid,
        FishInstrumentControlAction action,
        int attempts)
    {
        var actionName = action.ToString();
        var hasValidTarget = TryGetEntity(targetNetUid, out var targetUid) && targetUid.Value.Valid;

        if (session.AttachedEntity is { Valid: true } actor)
        {
            if (hasValidTarget)
            {
                var logMsg =
                    $"Instrument control spam blocked: {session.Name} ({session.UserId}, {ToPrettyString(actor)}) spammed {actionName} on {ToPrettyString(targetUid!.Value)} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)";

                Log.Warning(logMsg);
                SendFishInstrumentSpamToAdminConsoles(logMsg);

                _adminLogSystem.Add(
                    LogType.Instrument,
                    LogImpact.Medium,
                    $"{ToPrettyString(actor):player} ({session.Name}) attempted to spam instrument {actionName} on {ToPrettyString(targetUid.Value):subject} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");
            }
            else
            {
                var logMsg =
                    $"Instrument control spam blocked: {session.Name} ({session.UserId}, {ToPrettyString(actor)}) spammed {actionName} on invalid entity {targetNetUid} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)";

                Log.Warning(logMsg);
                SendFishInstrumentSpamToAdminConsoles(logMsg);

                _adminLogSystem.Add(
                    LogType.Instrument,
                    LogImpact.Medium,
                    $"{ToPrettyString(actor):player} ({session.Name}) attempted to spam instrument {actionName} on invalid entity {targetNetUid} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");
            }

            return;
        }

        var sessionLogMsg =
            $"Instrument control spam blocked: session {session.Name} ({session.UserId}) spammed {actionName} on {targetNetUid} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)";

        Log.Warning(sessionLogMsg);
        SendFishInstrumentSpamToAdminConsoles(sessionLogMsg);

        _adminLogSystem.Add(
            LogType.Instrument,
            LogImpact.Medium,
            $"Session {session.Name} ({session.UserId}) attempted to spam instrument {actionName} on {targetNetUid} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");
    }

    /// <summary>
    /// Отправляет предупреждение о спаме напрямую в консоль активных админов (unicast MsgConCmdAck только на каналы админов).
    /// Обычные игроки пакет не получают и не могут его перехватить.
    /// </summary>
    private void SendFishInstrumentSpamToAdminConsoles(string message)
    {
        FormattedMessage? formatted = null;

        foreach (var admin in _adminManager.ActiveAdmins)
        {
            if (!admin.Channel.IsConnected || !_adminManager.IsAdmin(admin))
                continue;

            if (formatted == null)
            {
                formatted = new FormattedMessage();
                formatted.PushColor(Color.Orange);
                formatted.AddText($"[MIDI SPAM] {message}");
                formatted.Pop();
            }

            _conHost.WriteLine(admin, formatted);
        }
    }

    internal enum FishInstrumentControlAction : byte
    {
        Start,
        Stop,
        SetFilteredChannel,
        SetMaster,
        ClearMaster,
    }

    private struct FishControlRateLimitState
    {
        public TimeSpan NextAllowedTime;
        public TimeSpan NextLogTime;
        public int SuppressedCount;
    }

    private struct FishChannelBurstState
    {
        public TimeSpan WindowEnd;
        public TimeSpan NextLogTime;
        public int Count;
        public int SuppressedCount;
    }

    private readonly record struct FishPendingInstrumentStart(
        ICommonSession Session,
        NetEntity TargetNetUid,
        TimeSpan ApplyAt);
}
