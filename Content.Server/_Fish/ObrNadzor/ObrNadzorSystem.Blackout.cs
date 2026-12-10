using System.Linq;
using System.Threading;
using Content.Server.Power.Components;
using Content.Shared.AlertLevel;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem
{
    private readonly Dictionary<EntityUid, StationBlackoutState> _blackoutStates = new();
    private readonly Dictionary<EntityUid, CancellationTokenSource> _pendingOversightActivations = new();

    private void BeginStationBlackout(
        EntityUid station,
        TimeSpan duration,
        ProtoId<AlertLevelPrototype> oversightLevel,
        TimeSpan oversightDelay)
    {
        CancelPendingOversightActivation(station);

        if (duration <= TimeSpan.Zero)
        {
            ScheduleOversightActivation(station, oversightLevel, oversightDelay);
            return;
        }

        var disabled = new List<EntityUid>();
        var largestGrid = _station.GetLargestGrid(station);
        if (largestGrid != null)
        {
            var query = AllEntityQuery<ApcComponent, TransformComponent>();
            while (query.MoveNext(out var apcUid, out var apc, out var xform))
            {
                if (!apc.MainBreakerEnabled)
                    continue;

                if (xform.GridUid != largestGrid.Value)
                    continue;

                if (!_stationMemberQuery.TryComp(xform.GridUid, out var member) || member.Station != station)
                    continue;

                _apc.ApcToggleBreaker(apcUid, apc);
                disabled.Add(apcUid);
            }
        }

        var now = _timing.CurTime;
        var candidateDeadline = now + duration;

        if (!_blackoutStates.TryGetValue(station, out var state))
        {
            state = new StationBlackoutState(candidateDeadline, oversightLevel, oversightDelay);
            _blackoutStates[station] = state;
        }
        else
        {
            // При повторном блэкауте на той же станции не откатываем свет и не вводим Надзор по первому таймеру.
            state.Cts?.Cancel();
            state.Cts?.Dispose();
            state.OversightLevel = oversightLevel;
            if (oversightDelay > state.OversightDelay)
                state.OversightDelay = oversightDelay;
            if (candidateDeadline > state.Deadline)
                state.Deadline = candidateDeadline;
        }

        foreach (var apcUid in disabled)
        {
            state.DisabledApcs.Add(apcUid);
        }

        var remaining = state.Deadline - now;
        if (remaining <= TimeSpan.Zero)
            remaining = duration;

        var cts = new CancellationTokenSource();
        state.Cts = cts;
        Timer.Spawn(remaining, () =>
        {
            if (_blackoutStates.TryGetValue(station, out var current) && ReferenceEquals(current.Cts, cts))
            {
                _blackoutStates.Remove(station);
                RestoreBlackout(current.DisabledApcs);
                ScheduleOversightActivation(station, current.OversightLevel, current.OversightDelay);
            }

            cts.Dispose();
        }, cts.Token);
    }

    private void ScheduleOversightActivation(
        EntityUid station,
        ProtoId<AlertLevelPrototype> oversightLevel,
        TimeSpan delay)
    {
        CancelPendingOversightActivation(station);

        if (delay <= TimeSpan.Zero)
        {
            ActivateOversightLevel(station, oversightLevel);
            return;
        }

        var cts = new CancellationTokenSource();
        _pendingOversightActivations[station] = cts;
        Timer.Spawn(delay, () =>
        {
            if (_pendingOversightActivations.TryGetValue(station, out var current) && ReferenceEquals(current, cts))
            {
                _pendingOversightActivations.Remove(station);
                ActivateOversightLevel(station, oversightLevel);
            }

            cts.Dispose();
        }, cts.Token);
    }

    private void CancelPendingOversightActivation(EntityUid station)
    {
        if (!_pendingOversightActivations.Remove(station, out var cts))
            return;

        cts.Cancel();
        cts.Dispose();
    }

    private void ReleaseStationOversight(EntityUid station, ProtoId<AlertLevelPrototype> oversightLevel)
    {
        if (_blackoutStates.Remove(station, out var blackoutState))
        {
            blackoutState.Cts?.Cancel();
            blackoutState.Cts?.Dispose();
            RestoreBlackout(blackoutState.DisabledApcs);
        }

        CancelPendingOversightActivation(station);

        if (!Exists(station) || TerminatingOrDeleted(station))
            return;

        if (!_alertLevel.IsLevelActive(station, oversightLevel))
            return;

        _alertLevel.TrySetAdditionalLevel(station, oversightLevel, enabled: false, playSound: false, announce: true, force: true);
    }

    private void PlayOversightStartSound(EntityUid station, ProtoId<AlertLevelPrototype> oversightLevel)
    {
        if (!_proto.Resolve(oversightLevel, out var detail) || detail.Sound == null)
            return;

        var filter = _station.GetInOwningStation(station);
        _audio.PlayGlobal(detail.Sound, filter, true);
    }

    private void ActivateOversightLevel(EntityUid station, ProtoId<AlertLevelPrototype> oversightLevel)
    {
        if (!Exists(station) || TerminatingOrDeleted(station))
            return;

        // FishNadzor имеет selectable: false, поэтому требуется force: true; звук nadzor.ogg уже проигран при перехвате контроля.
        // Вызываем DispatchStationAnnouncement напрямую, чтобы использовать собственный текст "дополнительный код" и озвучить его через TTS динамиков станции.
        if (!_alertLevel.TrySetAdditionalLevel(station, oversightLevel, enabled: true, playSound: false, announce: false, force: true))
            return;

        if (!_proto.Resolve(oversightLevel, out var detail))
            return;

        var sender = MetaData(station).EntityName;
        var announcement = Loc.GetString("alert-level-fish-nadzor-code-announcement",
            ("name", detail.LocalizedName),
            ("announcement", _alertLevel.AlertLevelAnnouncement(detail)));

        // Отправляем сообщение в чат всем игрокам станции напрямую, чтобы отсутствие рабочих динамиков не блокировало оповещение.
        if (TryComp(station, out StationDataComponent? stationData))
        {
            var wrappedMessage = Loc.GetString(
                "chat-manager-sender-announcement-wrap-message",
                ("sender", sender),
                ("message", FormattedMessage.EscapeText(announcement)));
            var filter = _station.GetInStation(stationData);
            if (filter.Recipients.Any())
                _chatManager.ChatMessageToManyFiltered(filter, ChatChannel.Radio, announcement, wrappedMessage, station, false, true, detail.Color);
        }

        _announcementSpeaker.DispatchAnnouncementToSpeakers(station, announcement);
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Station Announcement on {station} from {sender}: {announcement}");
    }

    private void RestoreBlackout(HashSet<EntityUid> disabled)
    {
        foreach (var apcUid in disabled)
        {
            if (!Exists(apcUid))
                continue;

            if (!_apcQuery.TryComp(apcUid, out var apc))
                continue;

            // Включаем только то, что мы выключили и что не ушло в защиту от перегрузки (TripFlag).
            if (apc.MainBreakerEnabled || apc.TripFlag)
                continue;

            _apc.ApcToggleBreaker(apcUid, apc);
        }
    }

    private void CancelPendingBlackouts()
    {
        foreach (var state in _blackoutStates.Values)
        {
            state.Cts?.Cancel();
            state.Cts?.Dispose();
        }

        _blackoutStates.Clear();

        foreach (var cts in _pendingOversightActivations.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }

        _pendingOversightActivations.Clear();
    }

    private sealed class StationBlackoutState(
        TimeSpan deadline,
        ProtoId<AlertLevelPrototype> oversightLevel,
        TimeSpan oversightDelay)
    {
        public TimeSpan Deadline = deadline;
        public ProtoId<AlertLevelPrototype> OversightLevel = oversightLevel;
        public TimeSpan OversightDelay = oversightDelay;
        public readonly HashSet<EntityUid> DisabledApcs = new();
        public CancellationTokenSource? Cts;
    }
}
