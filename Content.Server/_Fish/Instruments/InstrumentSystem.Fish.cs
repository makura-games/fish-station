using Content.Shared.Database;
using Content.Shared.Instruments;
using Robust.Shared.Network;
using Robust.Shared.Player;

// ReSharper disable once CheckNamespace
namespace Content.Server.Instruments;

/// <summary>
/// Fish: защита от спама управляющими сетевыми событиями музыкальных инструментов
/// (Start/Stop, SetFilteredChannel, SetMaster) с ограничением 1 секунда и логированием попыток спама.
/// </summary>
public sealed partial class InstrumentSystem
{
    /// <summary>
    /// Минимальный интервал между повторными управляющими командами инструмента от одной сессии.
    /// </summary>
    internal static readonly TimeSpan FishInstrumentControlCooldown = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Минимальный интервал между повторными записями в лог при непрерывном спаме, чтобы сам логгер не стал вектором DoS.
    /// </summary>
    private static readonly TimeSpan FishInstrumentSpamLogInterval = TimeSpan.FromSeconds(5);

    private readonly Dictionary<(NetUserId UserId, FishInstrumentControlAction Action), FishControlRateLimitState> _fishControlRateLimits = [];

    internal void ClearFishInstrumentControlRateLimits()
    {
        _fishControlRateLimits.Clear();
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
                Log.Warning(
                    $"Instrument control spam blocked: {session.Name} ({session.UserId}, {ToPrettyString(actor)}) spammed {actionName} on {ToPrettyString(targetUid!.Value)} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");

                _adminLogSystem.Add(
                    LogType.Instrument,
                    LogImpact.Medium,
                    $"{ToPrettyString(actor):player} ({session.Name}) attempted to spam instrument {actionName} on {ToPrettyString(targetUid.Value):subject} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");
            }
            else
            {
                Log.Warning(
                    $"Instrument control spam blocked: {session.Name} ({session.UserId}, {ToPrettyString(actor)}) spammed {actionName} on invalid entity {targetNetUid} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");

                _adminLogSystem.Add(
                    LogType.Instrument,
                    LogImpact.Medium,
                    $"{ToPrettyString(actor):player} ({session.Name}) attempted to spam instrument {actionName} on invalid entity {targetNetUid} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");
            }

            return;
        }

        Log.Warning(
            $"Instrument control spam blocked: session {session.Name} ({session.UserId}) spammed {actionName} on {targetNetUid} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");

        _adminLogSystem.Add(
            LogType.Instrument,
            LogImpact.Medium,
            $"Session {session.Name} ({session.UserId}) attempted to spam instrument {actionName} on {targetNetUid} (blocked {attempts} attempts within {FishInstrumentControlCooldown.TotalSeconds:0.#}s cooldown)");
    }

    internal enum FishInstrumentControlAction : byte
    {
        Start,
        Stop,
        SetFilteredChannel,
        SetMaster,
    }

    private struct FishControlRateLimitState
    {
        public TimeSpan NextAllowedTime;
        public TimeSpan NextLogTime;
        public int SuppressedCount;
    }
}
