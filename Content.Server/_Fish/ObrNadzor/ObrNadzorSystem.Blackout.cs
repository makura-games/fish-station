using System.Threading;
using Content.Server.Power.Components;
using Content.Shared.AlertLevel;
using Content.Shared.Station.Components;
using Robust.Shared.Prototypes;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem
{
    private readonly Dictionary<EntityUid, StationBlackoutState> _blackoutStates = new();
    private readonly Dictionary<EntityUid, CancellationTokenSource> _lockdownTokens = new();

    private void BeginStationBlackout(EntityUid station, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
            return;

        var largestGrid = _station.GetLargestGrid(station);
        if (largestGrid == null)
            return;

        var disabled = new List<EntityUid>();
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

        var now = _timing.CurTime;
        var candidateDeadline = now + duration;

        if (!_blackoutStates.TryGetValue(station, out var state))
        {
            if (disabled.Count == 0)
                return;

            state = new StationBlackoutState(candidateDeadline);
            _blackoutStates[station] = state;
        }
        else
        {
            // При повторном блэкауте на той же станции не откатываем свет по первому таймеру.
            state.Cts?.Cancel();
            state.Cts?.Dispose();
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
            }

            cts.Dispose();
        }, cts.Token);
    }

    private void ScheduleStationLockdown(EntityUid station, ProtoId<AlertLevelPrototype> lockdownLevel, TimeSpan delay)
    {
        // Если отсчёт до локдауна по этой станции уже идёт, не сдвигаем его повторно.
        if (_lockdownTokens.ContainsKey(station))
            return;

        if (delay <= TimeSpan.Zero)
        {
            ActivateStationLockdown(station, lockdownLevel);
            return;
        }

        var cts = new CancellationTokenSource();
        _lockdownTokens[station] = cts;
        Timer.Spawn(delay, () =>
        {
            if (_lockdownTokens.TryGetValue(station, out var current) && ReferenceEquals(current, cts))
                _lockdownTokens.Remove(station);

            cts.Dispose();
            ActivateStationLockdown(station, lockdownLevel);
        }, cts.Token);
    }

    private void ActivateStationLockdown(EntityUid station, ProtoId<AlertLevelPrototype> lockdownLevel)
    {
        if (!Exists(station) || TerminatingOrDeleted(station))
            return;

        if (_alertLevel.IsLevelActive(station, lockdownLevel))
            return;

        // Sierra имеет selectable: false, поэтому требуется force: true.
        _alertLevel.TrySetAdditionalLevel(station, lockdownLevel, enabled: true, playSound: true, announce: true, force: true);
    }

    private void RestoreBlackout(HashSet<EntityUid> disabled)
    {
        foreach (var apcUid in disabled)
        {
            if (!Exists(apcUid))
                continue;

            if (!_apcQuery.TryComp(apcUid, out var apc))
                continue;

            // Включаем только то, что мы выключили и что всё ещё выключено.
            if (apc.MainBreakerEnabled)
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

        foreach (var cts in _lockdownTokens.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }

        _lockdownTokens.Clear();
    }

    private sealed class StationBlackoutState(TimeSpan deadline)
    {
        public TimeSpan Deadline = deadline;
        public readonly HashSet<EntityUid> DisabledApcs = new();
        public CancellationTokenSource? Cts;
    }
}
