using System.Diagnostics.CodeAnalysis;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Mobs;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem
{
    private void OnTakeoverMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorTakeoverBuiMsg args)
    {
        TryStartTakeover(ent, args.Actor, args.StationId);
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

    public bool CanReleaseSession(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!ent.Comp.SessionActive)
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

        EndSession(ent, clearOversightLevel: true);
        return true;
    }

    public bool CanStartTakeover(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        int stationId,
        [NotNullWhen(true)] out EntityUid? station,
        bool quiet = false)
    {
        station = null;

        if (ent.Comp.SessionActive)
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

        if (!HasConsoleAccess(ent, actor))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("lock-comp-has-user-access-fail"), ent, actor);
            return false;
        }

        if (!TryResolveWhitelistedStation(ent, stationId, out station))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("obr-nadzor-no-station"), actor, actor);
            return false;
        }

        return true;
    }

    public bool TryStartTakeover(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor, int stationId)
    {
        if (!CanStartTakeover(ent, actor, stationId, out var station))
            return false;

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

        var session = EnsureComp<ObrNadzorSessionComponent>(actor);
        session.Console = ent.Owner;
        session.Ending = false;
        EntityUid? actionUid = null;
        _actions.AddAction(actor, ref actionUid, ReleaseAction);
        session.ReleaseAction = actionUid;
        Dirty(actor, session);

        GrantRadioInterception(actor, station.Value, ent);

        ent.Comp.SessionActive = true;
        ent.Comp.OperatorBody = actor;
        ent.Comp.TargetStation = station;
        ent.Comp.ActiveSubnet = null;
        ent.Comp.ActiveCamera = null;
        ent.Comp.ActiveCameraAddress = string.Empty;
        Dirty(ent);

        SyncOpenUiViewers(ent);
        RefreshUiState(ent);
        return true;
    }

    private void EndSession(
        Entity<ObrNadzorConsoleComponent> ent,
        bool fromSession = false,
        bool clearOversightLevel = false)
    {
        var body = ent.Comp.OperatorBody;
        var targetStation = ent.Comp.TargetStation;
        var oversightLevel = ent.Comp.OversightAlertLevel;

        // Идемпотентность: повторный вызов — no-op.
        if (!ent.Comp.SessionActive && body == null && targetStation == null && ent.Comp.ActiveViewers.Count == 0)
            return;

        if (body != null && Exists(body.Value) && _sessionQuery.TryComp(body.Value, out var session))
            session.Ending = true;

        DisconnectCamera(ent, refreshUi: false);
        ClearAllViewers(ent);

        if (body != null && Exists(body.Value))
        {
            RevokeRadioInterception(body.Value);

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

        ent.Comp.SessionActive = false;
        ent.Comp.OperatorBody = null;
        ent.Comp.TargetStation = null;
        ent.Comp.ActiveSubnet = null;
        ent.Comp.ActiveCamera = null;
        ent.Comp.ActiveCameraAddress = string.Empty;
        Dirty(ent);

        if (clearOversightLevel
            && targetStation != null
            && !HasOtherActiveConsoleOnStation(ent.Owner, targetStation.Value))
        {
            ReleaseStationOversight(targetStation.Value, oversightLevel);
        }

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
