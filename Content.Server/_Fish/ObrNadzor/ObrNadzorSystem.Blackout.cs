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

    private void BeginStationBlackout(
        EntityUid station,
        TimeSpan duration,
        ProtoId<AlertLevelPrototype> oversightLevel)
    {
        if (duration <= TimeSpan.Zero)
        {
            ActivateOversightLevel(station, oversightLevel);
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
            state = new StationBlackoutState(candidateDeadline, oversightLevel);
            _blackoutStates[station] = state;
        }
        else
        {
            // При повторном блэкауте на той же станции не откатываем свет и не вводим Надзор по первому таймеру.
            state.Cts?.Cancel();
            state.Cts?.Dispose();
            state.OversightLevel = oversightLevel;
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
                ActivateOversightLevel(station, current.OversightLevel);
            }

            cts.Dispose();
        }, cts.Token);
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

        if (_alertLevel.IsLevelActive(station, oversightLevel))
            return;

        // FishNadzor имеет selectable: false, поэтому требуется force: true; звук nadzor.ogg уже проигран при перехвате контроля.
        _alertLevel.TrySetAdditionalLevel(station, oversightLevel, enabled: true, playSound: false, announce: true, force: true);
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
    }

    private sealed class StationBlackoutState(TimeSpan deadline, ProtoId<AlertLevelPrototype> oversightLevel)
    {
        public TimeSpan Deadline = deadline;
        public ProtoId<AlertLevelPrototype> OversightLevel = oversightLevel;
        public readonly HashSet<EntityUid> DisabledApcs = new();
        public CancellationTokenSource? Cts;
    }
}
