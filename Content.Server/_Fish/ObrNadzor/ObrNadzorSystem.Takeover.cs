using System.Diagnostics.CodeAnalysis;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Chat;
using Content.Shared.Mobs;
using Robust.Shared.Utility;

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

        EndSession((session.Console, console));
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

        // Глаз уже удаляется — EndSession не должен QueueDel его повторно.
        if (console.RemoteEntity != null && TryGetEntity(console.RemoteEntity, out var eye) && eye == ent.Owner)
        {
            console.RemoteEntity = null;
            Dirty(ent.Comp.Console, console);
        }

        // Уже чистимся из EndSession — повторный заход не нужен.
        if (console.OperatorBody == null && console.RemoteEntity == null)
            return;

        EndSession((ent.Comp.Console, console));
    }

    public bool CanReleaseSession(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (ent.Comp.RemoteEntity == null)
            return false;

        // Снять контроль: сам оператор, либо другой с доступом ЦК.
        return actor == ent.Comp.OperatorBody || _access.IsAllowed(actor, ent);
    }

    public bool TryReleaseSession(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!CanReleaseSession(ent, actor))
            return false;

        EndSession(ent);
        return true;
    }

    public bool CanStartTakeover(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        out EntityUid beacon,
        [NotNullWhen(true)] out EntityUid? station,
        out bool invalidBeacon)
    {
        beacon = default;
        station = null;
        invalidBeacon = false;

        if (ent.Comp.RemoteEntity != null)
        {
            _popup.PopupEntity(Loc.GetString("obr-nadzor-session-active"), actor, actor);
            return false;
        }

        // Одна сессия на оператора — нельзя взять вторую консоль параллельно.
        if (_sessionQuery.HasComp(actor))
        {
            _popup.PopupEntity(Loc.GetString("obr-nadzor-session-active"), actor, actor);
            return false;
        }

        if (ent.Comp.Opener != actor || ent.Comp.TargetBeacon is not { } targetBeacon)
        {
            _popup.PopupEntity(Loc.GetString("obr-nadzor-need-observe"), actor, actor);
            return false;
        }

        beacon = targetBeacon;
        if (!TryValidateBeacon(ent, beacon, out station))
        {
            _popup.PopupEntity(Loc.GetString("obr-nadzor-no-station"), actor, actor);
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

        // Если на целевой станции ещё нет кода локдаун (Sierra) — блэкаут + nadzor.ogg + локдаун через 30 с.
        if (!_alertLevel.IsLevelActive(station.Value, ent.Comp.LockdownAlertLevel))
        {
            AnnounceNadzor(station.Value, ent.Comp);
            BeginStationBlackout(station.Value, ent.Comp.BlackoutDuration);
            ScheduleStationLockdown(station.Value, ent.Comp.LockdownAlertLevel, ent.Comp.LockdownDelay);
        }

        var eye = SpawnAtPosition(ent.Comp.RemoteEntityProto, Transform(beacon).Coordinates);
        ent.Comp.RemoteEntity = GetNetEntity(eye);

        var marker = EnsureComp<ObrNadzorEyeComponent>(eye);
        marker.Console = ent.Owner;
        Dirty(eye, marker);

        var session = EnsureComp<ObrNadzorSessionComponent>(actor);
        session.Console = ent.Owner;
        EntityUid? actionUid = null;
        _actions.AddAction(actor, ref actionUid, ReleaseAction);
        session.ReleaseAction = actionUid;
        Dirty(actor, session);

        AddVirtualItems(actor, ent.Owner);
        SetEye(actor, eye, ent.Owner);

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
                    RemCompDeferred<ObrNadzorSessionComponent>(body.Value);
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

        // Консоль может уже удаляться — UI только если ещё жива.
        if (Exists(ent.Owner) && !Terminating(ent.Owner))
            RefreshUiState(ent);
    }

    /// <summary>
    /// Текстовое и звуковое объявление надзора на всю целевую станцию (без TTS и без зависимости от динамиков).
    /// </summary>
    private void AnnounceNadzor(EntityUid station, ObrNadzorConsoleComponent console)
    {
        if (!_stationDataQuery.TryComp(station, out var stationData))
            return;

        var sender = Loc.GetString("obr-nadzor-announcement-sender");
        var message = Loc.GetString("obr-nadzor-announcement");
        var wrapped = Loc.GetString(
            "chat-manager-sender-announcement-wrap-message",
            ("sender", sender),
            ("message", FormattedMessage.EscapeText(message)));

        var filter = _station.GetInStation(stationData);
        _chatManager.ChatMessageToManyFiltered(
            filter,
            ChatChannel.Radio,
            message,
            wrapped,
            station,
            hideChat: false,
            recordReplay: true,
            colorOverride: console.AnnouncementColor,
            audioPath: null,
            audioVolume: 0f);

        if (console.AnnouncementSound != null)
            _audio.PlayGlobal(console.AnnouncementSound, filter, true);
    }
}
