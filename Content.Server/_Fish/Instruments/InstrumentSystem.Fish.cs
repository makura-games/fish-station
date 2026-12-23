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
/// (Start/Stop, SetFilteredChannel, SetMaster) с ограничением 1 секунда и логированием попыток спама.
/// </summary>
public sealed partial class InstrumentSystem
{
    [Dependency] private readonly IAdminManager _adminManager = default!;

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
        var actionRu = GetFishControlActionRussianName(action);
        var cooldownSeconds = $"{FishInstrumentControlCooldown.TotalSeconds:0.#}";
        var hasValidTarget = TryGetEntity(targetNetUid, out var targetUid) && targetUid.Value.Valid;

        if (session.AttachedEntity is { Valid: true } actor)
        {
            if (hasValidTarget)
            {
                Log.Warning(
                    $"Instrument control spam blocked: {session.Name} ({session.UserId}, {ToPrettyString(actor)}) spammed {actionName} on {ToPrettyString(targetUid!.Value)} (blocked {attempts} attempts within {cooldownSeconds}s cooldown)");

                SendFishInstrumentSpamToAdminConsoles(
                    $"Игрок {session.Name} ({ToPrettyString(actor)}) спамит действием «{actionRu}» на инструменте {ToPrettyString(targetUid.Value)} — заблокировано попыток: {attempts} (лимит {cooldownSeconds}с)");

                _adminLogSystem.Add(
                    LogType.Instrument,
                    LogImpact.Medium,
                    $"{ToPrettyString(actor):player} ({session.Name}) спамит действием «{actionRu}» на инструменте {ToPrettyString(targetUid.Value):subject} (заблокировано попыток: {attempts}, лимит {cooldownSeconds}с)");
            }
            else
            {
                Log.Warning(
                    $"Instrument control spam blocked: {session.Name} ({session.UserId}, {ToPrettyString(actor)}) spammed {actionName} on invalid entity {targetNetUid} (blocked {attempts} attempts within {cooldownSeconds}s cooldown)");

                SendFishInstrumentSpamToAdminConsoles(
                    $"Игрок {session.Name} ({ToPrettyString(actor)}) спамит действием «{actionRu}» на несуществующей сущности {targetNetUid} — заблокировано попыток: {attempts} (лимит {cooldownSeconds}с)");

                _adminLogSystem.Add(
                    LogType.Instrument,
                    LogImpact.Medium,
                    $"{ToPrettyString(actor):player} ({session.Name}) спамит действием «{actionRu}» на несуществующей сущности {targetNetUid} (заблокировано попыток: {attempts}, лимит {cooldownSeconds}с)");
            }

            return;
        }

        Log.Warning(
            $"Instrument control spam blocked: session {session.Name} ({session.UserId}) spammed {actionName} on {targetNetUid} (blocked {attempts} attempts within {cooldownSeconds}s cooldown)");

        SendFishInstrumentSpamToAdminConsoles(
            $"Сессия {session.Name} ({session.UserId}) спамит действием «{actionRu}» на сущности {targetNetUid} — заблокировано попыток: {attempts} (лимит {cooldownSeconds}с)");

        _adminLogSystem.Add(
            LogType.Instrument,
            LogImpact.Medium,
            $"Сессия {session.Name} ({session.UserId}) спамит действием «{actionRu}» на сущности {targetNetUid} (заблокировано попыток: {attempts}, лимит {cooldownSeconds}с)");
    }

    private static string GetFishControlActionRussianName(FishInstrumentControlAction action)
    {
        return action switch
        {
            FishInstrumentControlAction.Start => "запуск (Start)",
            FishInstrumentControlAction.Stop => "остановка (Stop)",
            FishInstrumentControlAction.SetFilteredChannel => "переключение канала (SetFilteredChannel)",
            FishInstrumentControlAction.SetMaster => "привязка к группе (SetMaster)",
            _ => action.ToString(),
        };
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
                formatted.AddText($"[MIDI СПАМ] {message}");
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
    }

    private struct FishControlRateLimitState
    {
        public TimeSpan NextAllowedTime;
        public TimeSpan NextLogTime;
        public int SuppressedCount;
    }
}
