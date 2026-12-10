using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._Sunrise.AnnouncementSpeaker;
using Content.Server.Actions;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.Medical.CrewMonitoring;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Radio;
using Content.Server.SurveillanceCamera;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Content.Shared.SurveillanceCamera.Components;
using Content.Shared.Tag;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private AlertLevelSystem _alertLevel = default!;
    [Dependency] private AnnouncementSpeakerSystem _announcementSpeaker = default!;
    [Dependency] private ApcSystem _apc = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SingletonDeviceNetServerSystem _singletonServer = default!;
    [Dependency] private SharedStationSystem _station = default!;
    [Dependency] private SurveillanceCameraSystem _surveillanceCameras = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private ViewSubscriberSystem _viewSubscriber = default!;

    [Dependency] private EntityQuery<AccessReaderComponent> _accessReaderQuery = default!;
    [Dependency] private EntityQuery<ActiveRadioComponent> _activeRadioQuery = default!;
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;
    [Dependency] private EntityQuery<ApcComponent> _apcQuery = default!;
    [Dependency] private EntityQuery<ApcPowerReceiverComponent> _powerReceiverQuery = default!;
    [Dependency] private EntityQuery<DeviceNetworkComponent> _deviceNetQuery = default!;
    [Dependency] private EntityQuery<HeadsetComponent> _headsetQuery = default!;
    [Dependency] private EntityQuery<IntrinsicRadioReceiverComponent> _intrinsicRadioReceiverQuery = default!;
    [Dependency] private EntityQuery<NavMapComponent> _navMapQuery = default!;
    [Dependency] private EntityQuery<ObrNadzorConsoleComponent> _consoleQuery = default!;
    [Dependency] private EntityQuery<ObrNadzorOperatorComponent> _operatorQuery = default!;
    [Dependency] private EntityQuery<ObrNadzorSessionComponent> _sessionQuery = default!;
    [Dependency] private EntityQuery<StationMemberComponent> _stationMemberQuery = default!;
    [Dependency] private EntityQuery<SurveillanceCameraComponent> _cameraQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly EntProtoId ReleaseAction = "FishActionObrNadzorRelease";
    private static readonly ProtoId<TagPrototype> PreventAccessLoggingTag = "PreventAccessLogging";

    private const float UiRefreshInterval = 2f;
    private float _refreshAccumulator;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ObrNadzorConsoleComponent, BeforeActivatableUIOpenEvent>(OnBeforeUiOpen);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, AfterActivatableUIOpenEvent>(OnAfterUiOpen);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, ActivatableUIOpenAttemptEvent>(OnUiOpenAttempt);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, BoundUIClosedEvent>(OnUiClosed);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, PowerChangedEvent>(OnConsolePowerChanged);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, ComponentShutdown>(OnConsoleShutdown);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, EntityTerminatingEvent>(OnConsoleTerminating);
        SubscribeLocalEvent<ObrNadzorConsoleComponent, SurveillanceCameraDeactivateEvent>(OnSurveillanceCameraDeactivate);

        Subs.BuiEvents<ObrNadzorConsoleComponent>(ObrNadzorUiKey.Key, subs =>
        {
            subs.Event<ObrNadzorTakeoverBuiMsg>(OnTakeoverMsg);
            subs.Event<ObrNadzorReleaseSessionBuiMsg>(OnReleaseMsg);
            subs.Event<ObrNadzorSwitchCameraBuiMsg>(OnSwitchCameraMsg);
            subs.Event<ObrNadzorSelectSubnetBuiMsg>(OnSelectSubnetMsg);
            subs.Event<ObrNadzorDisconnectCameraBuiMsg>(OnDisconnectCameraMsg);
            subs.Event<ObrNadzorRefreshBuiMsg>(OnRefreshMsg);
        });

        SubscribeLocalEvent<ObrNadzorReleaseSessionEvent>(OnReleaseAction);

        SubscribeLocalEvent<ObrNadzorSessionComponent, ComponentShutdown>(OnSessionShutdown);
        SubscribeLocalEvent<ObrNadzorSessionComponent, EntityTerminatingEvent>(OnSessionTerminating);
        SubscribeLocalEvent<ObrNadzorOperatorComponent, MobStateChangedEvent>(OnOperatorMobStateChanged);

        SubscribeLocalEvent<PlayerDetachedEvent>(OnAnyPlayerDetached);
        SubscribeLocalEvent<RadioReceiveAttemptEvent>(OnRadioReceiveAttempt);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        _proto.PrototypesReloaded += OnPrototypesReloaded;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _refreshAccumulator += frameTime;
        if (_refreshAccumulator < UiRefreshInterval)
            return;

        _refreshAccumulator -= UiRefreshInterval;

        var query = EntityQueryEnumerator<ObrNadzorConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!_ui.IsUiOpen(uid, ObrNadzorUiKey.Key))
                continue;

            RevokeUnauthorizedViewers((uid, comp));

            if (comp.SessionActive && _ui.IsUiOpen(uid, ObrNadzorUiKey.Key))
                RefreshUiState((uid, comp));
        }
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _proto.PrototypesReloaded -= OnPrototypesReloaded;
        CancelPendingBlackouts();
        _cameraViewerLeases.Clear();
        _frequencyLookup = null;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        CancelPendingBlackouts();
        _cameraViewerLeases.Clear();
    }

    private void OnAnyPlayerDetached(PlayerDetachedEvent ev)
    {
        var query = EntityQueryEnumerator<ObrNadzorConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.ActiveViewers.Contains(ev.Entity))
                RemoveViewer((uid, comp), ev.Entity, ev.Player);

            if (comp.OperatorBody == ev.Entity)
                EndSession((uid, comp));
        }
    }

    private void OnRadioReceiveAttempt(ref RadioReceiveAttemptEvent ev)
    {
        // Если у оператора надета гарнитура, глушим на ней каналы, которые уже принимает сам оператор (без дубликатов).
        if (_headsetQuery.TryComp(ev.RadioReceiver, out var headset) && headset.IsEquipped)
        {
            var wearer = _xformQuery.GetComponent(ev.RadioReceiver).ParentUid;
            if (_operatorQuery.TryComp(wearer, out var wearerOp) && wearerOp.ObservedChannels.Contains(ev.Channel.ID))
                ev.Cancelled = true;

            return;
        }

        // Для перехваченных станцией каналов проверяем карту целевой станции (если это не личный канал и не LongRange).
        if (!_operatorQuery.TryComp(ev.RadioReceiver, out var op))
            return;

        if (!op.ObservedChannels.Contains(ev.Channel.ID))
            return;

        if (op.PreviousReceiveAllChannels || op.PreviousChannels.Contains(ev.Channel.ID))
            return;

        if (ev.Channel.LongRange)
            return;

        if (op.TargetStation is not { } targetStation || !Exists(targetStation))
        {
            ev.Cancelled = true;
            return;
        }

        var targetGrid = _station.GetLargestGrid(targetStation);
        if (targetGrid == null || !Exists(targetGrid.Value))
        {
            ev.Cancelled = true;
            return;
        }

        var sourceMap = _xformQuery.GetComponent(ev.RadioSource).MapID;
        var targetMap = _xformQuery.GetComponent(targetGrid.Value).MapID;
        if (sourceMap != targetMap && !op.PreviousGlobalReceive && sourceMap != _xformQuery.GetComponent(ev.RadioReceiver).MapID)
            ev.Cancelled = true;
    }

    private void OnUiOpenAttempt(Entity<ObrNadzorConsoleComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!_access.IsAllowed(args.User, ent))
            args.Cancel();
    }

    private void OnBeforeUiOpen(Entity<ObrNadzorConsoleComponent> ent, ref BeforeActivatableUIOpenEvent args)
    {
        RefreshUiState(ent);
    }

    private void OnAfterUiOpen(Entity<ObrNadzorConsoleComponent> ent, ref AfterActivatableUIOpenEvent args)
    {
        if (!ent.Comp.SessionActive)
            return;

        AddViewer(ent, args.User);
        RefreshUiState(ent);
    }

    private void OnUiOpened(Entity<ObrNadzorConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (ent.Comp.SessionActive)
            AddViewer(ent, args.Actor);

        RefreshUiState(ent);
    }

    private void OnUiClosed(Entity<ObrNadzorConsoleComponent> ent, ref BoundUIClosedEvent args)
    {
        RemoveViewer(ent, args.Actor);
    }

    private void OnConsolePowerChanged(Entity<ObrNadzorConsoleComponent> ent, ref PowerChangedEvent args)
    {
        if (args.Powered)
            return;

        ForceCleanupConsole(ent);
        _ui.CloseUi(ent.Owner, ObrNadzorUiKey.Key);
    }

    private void OnConsoleShutdown(Entity<ObrNadzorConsoleComponent> ent, ref ComponentShutdown args)
    {
        ForceCleanupConsole(ent);
    }

    private void OnConsoleTerminating(Entity<ObrNadzorConsoleComponent> ent, ref EntityTerminatingEvent args)
    {
        ForceCleanupConsole(ent);
    }

    private void ForceCleanupConsole(Entity<ObrNadzorConsoleComponent> ent)
    {
        if (ent.Comp.SessionActive || ent.Comp.OperatorBody != null || ent.Comp.ActiveViewers.Count > 0)
            EndSession(ent);
    }

    private void RefreshUiState(Entity<ObrNadzorConsoleComponent> ent)
    {
        var stations = _station.GetStations();
        var stationEntries = new Dictionary<int, ObrNadzorStationEntry>();

        foreach (var station in stations)
        {
            if (!TryComp(station, out MetaDataComponent? meta) || meta.EntityPrototype == null)
                continue;

            if (!ent.Comp.StationWhitelist.Contains(meta.EntityPrototype.ID))
                continue;

            if (_station.GetLargestGrid(station) == null)
                continue;

            stationEntries.Add(station.Id, new ObrNadzorStationEntry
            {
                StationId = station.Id,
                Name = meta.EntityName,
            });
        }

        EntityUid? targetGrid = null;
        string targetStationName = string.Empty;
        int? targetStationId = null;
        var subnets = new HashSet<ProtoId<Content.Shared.DeviceNetwork.DeviceFrequencyPrototype>>();
        var cameras = new Dictionary<string, string>();
        var crewSensors = new List<Content.Shared.Medical.SuitSensors.SuitSensorStatus>();
        var hasCrewServer = false;

        if (ent.Comp.SessionActive && ent.Comp.TargetStation is { } targetStation && Exists(targetStation))
        {
            targetStationId = targetStation.Id;
            targetStationName = MetaData(targetStation).EntityName;
            targetGrid = _station.GetLargestGrid(targetStation);

            if (targetGrid != null && Exists(targetGrid.Value))
            {
                EnsureComp<NavMapComponent>(targetGrid.Value);
                EnsureComp<SurveillanceCameraMapComponent>(targetGrid.Value);
            }

            if (ent.Comp.ActiveCamera is { } currentCam
                && (!Exists(currentCam)
                    || !_cameraQuery.TryComp(currentCam, out var currentCamComp)
                    || _station.GetOwningStation(currentCam) != targetStation
                    || !IsCameraOperational(currentCam, currentCamComp)))
            {
                DisconnectCamera(ent, refreshUi: false);
            }

            CollectStationCameras(ent, targetStation, subnets, cameras);
            crewSensors = CollectStationCrewSensors(targetStation, out hasCrewServer);
        }
        else if (ent.Comp.ActiveCamera != null)
        {
            DisconnectCamera(ent, refreshUi: false);
        }

        NetEntity? activeCameraNet = null;
        if (ent.Comp.ActiveCamera is { } activeCam && Exists(activeCam))
            activeCameraNet = GetNetEntity(activeCam);

        _ui.SetUiState(ent.Owner, ObrNadzorUiKey.Key, new ObrNadzorBuiState
        {
            Stations = stationEntries,
            SessionActive = ent.Comp.SessionActive,
            TargetStationId = targetStationId,
            TargetStationName = targetStationName,
            TargetGrid = targetGrid != null ? GetNetEntity(targetGrid.Value) : null,
            ActiveCamera = activeCameraNet,
            ActiveCameraAddress = ent.Comp.ActiveCameraAddress,
            ActiveSubnet = ent.Comp.ActiveSubnet,
            Subnets = subnets,
            Cameras = cameras,
            CrewSensors = crewSensors,
            HasCrewServer = hasCrewServer,
        });
    }

    private bool TryResolveWhitelistedStation(
        Entity<ObrNadzorConsoleComponent> ent,
        int stationId,
        [NotNullWhen(true)] out EntityUid? station)
    {
        station = null;

        foreach (var candidate in _station.GetStations())
        {
            if (candidate.Id != stationId)
                continue;

            if (!TryComp(candidate, out MetaDataComponent? meta) || meta.EntityPrototype == null)
                return false;

            if (!ent.Comp.StationWhitelist.Contains(meta.EntityPrototype.ID))
                return false;

            if (_station.GetLargestGrid(candidate) == null)
                return false;

            station = candidate;
            return true;
        }

        return false;
    }

    private bool HasOtherActiveConsoleOnStation(EntityUid excludeConsole, EntityUid station)
    {
        var query = EntityQueryEnumerator<ObrNadzorConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (uid == excludeConsole)
                continue;

            if (comp.SessionActive && comp.TargetStation == station)
                return true;
        }

        return false;
    }

    private bool HasConsoleAccess(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!_accessReaderQuery.TryComp(ent.Owner, out var reader) || !reader.Enabled)
            return true;

        var accessSources = _access.FindPotentialAccessItems(actor);
        var access = _access.FindAccessTags(actor, accessSources);
        _access.FindStationRecordKeys(actor, out var stationKeys, accessSources);
        return _access.IsAllowed(access, stationKeys, ent.Owner, reader);
    }

    private void RevokeUnauthorizedViewers(Entity<ObrNadzorConsoleComponent> ent)
    {
        var actors = _ui.GetActors(ent.Owner, ObrNadzorUiKey.Key).ToList();
        foreach (var viewer in actors)
        {
            if (HasConsoleAccess(ent, viewer))
                continue;

            _ui.CloseUi(ent.Owner, ObrNadzorUiKey.Key, viewer);
        }
    }
}
