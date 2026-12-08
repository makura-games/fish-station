using System.Diagnostics.CodeAnalysis;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Mobs;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem
{
    private void OnTakeoverMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorTakeoverBuiMsg args)
    {
        TryStartTakeover(ent, args.Actor);
    }

    private void OnReleaseMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorReleaseSessionBuiMsg args)
    {
        TryReleaseSession(ent, args.Actor);
    }

    private void OnReleaseAction(ObrNadzorReleaseSessionEvent args)
    {
        if (args.Handled)
            return;

        if (!_sessionQuery.TryComp(args.Performer, out var session))
            return;

        if (!_consoleQuery.TryComp(session.Console, out var console))
            return;

        if (TryReleaseSession((session.Console, console), args.Performer))
            args.Handled = true;
    }

    private void OnSessionShutdown(Entity<ObrNadzorSessionComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Ending)
            return;

        if (!_consoleQuery.TryComp(ent.Comp.Console, out var console))
            return;

        EndSession((ent.Comp.Console, console), fromSession: true);
    }

    private void OnSessionTerminating(Entity<ObrNadzorSessionComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Ending)
            return;

        if (!_consoleQuery.TryComp(ent.Comp.Console, out var console))
            return;

        EndSession((ent.Comp.Console, console), fromSession: true);
    }

    private void OnOperatorMobStateChanged(Entity<ObrNadzorOperatorComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        if (!_consoleQuery.TryComp(ent.Comp.Console, out var console))
            return;

        EndSession((ent.Comp.Console, console));
    }

    private void OnEyeTerminating(Entity<ObrNadzorEyeComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!_consoleQuery.TryComp(ent.Comp.Console, out var console))
            return;

        if (console.RemoteEntity == null || !TryGetEntity(console.RemoteEntity, out var eye) || eye != ent.Owner)
            return;

        // Глаз уже удаляется — EndSession не должен QueueDel его повторно.
        console.RemoteEntity = null;
        Dirty(ent.Comp.Console, console);

        EndSession((ent.Comp.Console, console));
    }

    public bool CanReleaseSession(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (ent.Comp.RemoteEntity == null)
            return false;

        // Снять контроль: сам оператор, либо другой с доступом ЦК (без записи в журнал доступа на этапе проверки).
        return actor == ent.Comp.OperatorBody || HasConsoleAccess(ent, actor);
    }

    public bool TryReleaseSession(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!CanReleaseSession(ent, actor))
            return false;

        if (actor != ent.Comp.OperatorBody
            && _accessReaderQuery.TryComp(ent.Owner, out var reader)
            && !_tag.HasTag(actor, PreventAccessLoggingTag))
        {
            _access.LogAccess((ent.Owner, reader), actor);
        }

        EndSession(ent);
        return true;
    }

    public bool CanStartTakeover(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        out EntityUid beacon,
        [NotNullWhen(true)] out EntityUid? station,
        out bool invalidBeacon,
        bool quiet = false)
    {
        beacon = default;
        station = null;
        invalidBeacon = false;

        if (ent.Comp.RemoteEntity != null)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("obr-nadzor-session-active"), actor, actor);
            return false;
        }

        // Одна сессия на оператора — нельзя взять вторую консоль параллельно.
        if (_sessionQuery.TryComp(actor, out var existingSession)
            && !existingSession.Ending
            && existingSession.LifeStage <= ComponentLifeStage.Running)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("obr-nadzor-session-active"), actor, actor);
            return false;
        }

        // Не затираем чужой relay, overlay ИИ или активную цель глаза у оператора.
        if (_relayQuery.HasComp(actor)
            || _stationAiOverlayQuery.HasComp(actor)
            || (_eyeQuery.TryComp(actor, out var eyeComp) && eyeComp.Target != null))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("obr-nadzor-operator-busy"), actor, actor);
            return false;
        }

        if (!HasConsoleAccess(ent, actor))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("lock-comp-has-user-access-fail"), ent, actor);
            return false;
        }

        if (ent.Comp.Opener != actor || ent.Comp.TargetBeacon is not { } targetBeacon)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("obr-nadzor-need-observe"), actor, actor);
            return false;
        }

        beacon = targetBeacon;
        if (!TryValidateBeacon(ent, beacon, out station))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("obr-nadzor-no-station"), actor, actor);
            invalidBeacon = true;
            return false;
        }

        if (ent.Comp.TargetStation == null || station != ent.Comp.TargetStation)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("obr-nadzor-beacon-station-changed"), actor, actor);
            invalidBeacon = true;
            return false;
        }

        return true;
    }

    public bool TryStartTakeover(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!CanStartTakeover(ent, actor, out var beacon, out var station, out var invalidBeacon))
        {
            if (invalidBeacon)
            {
                ClearTargeting(ent);
                RefreshUiState(ent);
            }

            return false;
        }

        // Если код "Надзор" ещё не введён — сразу проигрываем nadzor.ogg и запускаем блэкаут, а сам код "Надзор" введётся с задержкой после окончания блэкаута.
        if (!_alertLevel.IsLevelActive(station.Value, ent.Comp.OversightAlertLevel))
        {
            if (!_blackoutStates.ContainsKey(station.Value))
                PlayOversightStartSound(station.Value, ent.Comp.OversightAlertLevel);

            BeginStationBlackout(
                station.Value,
                ent.Comp.BlackoutDuration,
                ent.Comp.OversightAlertLevel,
                ent.Comp.OversightDelay);
        }

        var eye = SpawnAtPosition(ent.Comp.RemoteEntityProto, Transform(beacon).Coordinates);
        ent.Comp.RemoteEntity = GetNetEntity(eye);

        var marker = EnsureComp<ObrNadzorEyeComponent>(eye);
        marker.Console = ent.Owner;
        Dirty(eye, marker);

        var session = EnsureComp<ObrNadzorSessionComponent>(actor);
        session.Console = ent.Owner;
        session.Ending = false;
        EntityUid? actionUid = null;
        _actions.AddAction(actor, ref actionUid, ReleaseAction);
        session.ReleaseAction = actionUid;
        Dirty(actor, session);

        AddVirtualItems(actor, ent.Owner);
        SetEye(actor, eye, ent);

        ent.Comp.OperatorBody = actor;
        ent.Comp.Opener = null;
        ent.Comp.TargetStation = station;
        Dirty(ent);
        RefreshUiState(ent);
        return true;
    }

    private void EndSession(Entity<ObrNadzorConsoleComponent> ent, bool fromSession = false)
    {
        var body = ent.Comp.OperatorBody;
        var remote = ent.Comp.RemoteEntity;

        // Идемпотентность: повторный вызов (eye terminate / session shutdown) — no-op.
        if (body == null && remote == null && ent.Comp.Opener == null && ent.Comp.TargetBeacon == null)
            return;

        if (body != null && Exists(body.Value) && _sessionQuery.TryComp(body.Value, out var session))
            session.Ending = true;

        if (body != null && Exists(body.Value))
        {
            RemoveEye(body.Value);
            _virtualItem.DeleteInHandsMatching(body.Value, ent.Owner);

            if (_sessionQuery.TryComp(body.Value, out var sessionComp))
            {
                _actions.RemoveAction(body.Value, sessionComp.ReleaseAction);
                if (!fromSession)
                {
                    if (Terminating(body.Value))
                        RemCompDeferred<ObrNadzorSessionComponent>(body.Value);
                    else
                        RemComp<ObrNadzorSessionComponent>(body.Value);
                }
            }
        }

        ent.Comp.RemoteEntity = null;
        ent.Comp.OperatorBody = null;
        ent.Comp.Opener = null;
        ent.Comp.TargetBeacon = null;
        ent.Comp.TargetStation = null;
        Dirty(ent);

        if (remote != null && TryGetEntity(remote, out var eye) && Exists(eye.Value))
            QueueDel(eye.Value);

        if (body != null && Exists(body.Value) && !TerminatingOrDeleted(body.Value))
            _ui.CloseUserUis(body.Value);

        // Консоль может уже удаляться — закрываем окно и обновляем состояние только если ещё жива.
        if (Exists(ent.Owner) && !Terminating(ent.Owner))
        {
            _ui.CloseUi(ent.Owner, ObrNadzorUiKey.Key);
            RefreshUiState(ent);
        }
    }
}
