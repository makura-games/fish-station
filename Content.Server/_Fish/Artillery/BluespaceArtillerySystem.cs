using System.Numerics;
using System.Threading;
using Content.Server.Chat.Systems;
using Content.Server.DeviceLinking.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Salvage.Expeditions;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Fish.Artillery;
using Content.Shared._Sunrise.BluespaceArtillery;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Examine;
using Content.Shared.Explosion;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server._Fish.Artillery;

public sealed partial class BluespaceArtillerySystem : SharedBluespaceArtillerySystem
{
    private const float UiUpdateInterval = 1.0f;

    [Dependency] private AudioSystem _audioServer = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _powerReceiver = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDeviceLinkSystem _deviceLink = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private ShuttleConsoleSystem _shuttleConsole = default!;
    [Dependency] private SharedShuttleSystem _shuttle = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;

    [Dependency] private EntityQuery<AccessReaderComponent> _accessReaderQuery = default!;
    [Dependency] private EntityQuery<PowerConsumerComponent> _powerConsumerQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<IFFComponent> _iffQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<FixturesComponent> _fixturesQuery = default!;
    [Dependency] private EntityQuery<StationMemberComponent> _stationMemberQuery = default!;
    [Dependency] private EntityQuery<SalvageShuttleComponent> _salvageShuttleQuery = default!;
    [Dependency] private EntityQuery<ArrivalsShuttleComponent> _arrivalsShuttleQuery = default!;

    private float _uiUpdateAccumulator;
    private readonly Dictionary<EntityUid, CancellationTokenSource> _activeCharges = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BluespaceArtilleryComponent, NewLinkEvent>(OnArtilleryNewLink);
        SubscribeLocalEvent<BluespaceArtilleryComponent, PortDisconnectedEvent>(OnArtilleryPortDisconnected);
        SubscribeLocalEvent<BluespaceArtilleryComponent, LinkAttemptEvent>(OnArtilleryLinkAttempt);
        SubscribeLocalEvent<BluespaceArtilleryComponent, MapInitEvent>(OnArtilleryMapInit);
        SubscribeLocalEvent<BluespaceArtilleryComponent, ExaminedEvent>(OnArtilleryExamined);
        SubscribeLocalEvent<BluespaceArtilleryConsoleComponent, LinkAttemptEvent>(OnConsoleLinkAttempt);
        SubscribeLocalEvent<BluespaceArtilleryConsoleComponent, PortDisconnectedEvent>(OnConsolePortDisconnected);
        SubscribeLocalEvent<BluespaceArtilleryConsoleComponent, MapInitEvent>(OnConsoleMapInit);
        SubscribeLocalEvent<BluespaceArtilleryConsoleComponent, NewLinkEvent>(OnConsoleNewLink);
        SubscribeLocalEvent<BluespaceArtilleryConsoleComponent, AfterActivatableUIOpenEvent>(OnAfterActivatableUIOpen);

        Subs.BuiEvents<BluespaceArtilleryConsoleComponent>(BluespaceArtilleryConsoleUiKey.Key, subs =>
        {
            subs.Event<BluespaceArtilleryFireMessage>(OnFireMessage);
            subs.Event<BluespaceArtillerySetCoordsMessage>(OnSetCoordsMessage);
            subs.Event<BluespaceArtillerySelectFireModeMessage>(OnSelectFireModeMessage);
            subs.Event<BluespaceArtilleryPreviewMessage>(OnPreviewMessage);
            subs.Event<BluespaceArtillerySelectTargetStationMessage>(OnSelectTargetStationMessage);
            subs.Event<BluespaceArtillerySelectTargetObjectMessage>(OnSelectTargetObjectMessage);
        });

        SubscribeLocalEvent<BluespaceArtilleryConsoleComponent, ComponentShutdown>(OnConsoleShutdown);
        SubscribeLocalEvent<BluespaceArtilleryComponent, ComponentShutdown>(OnArtilleryShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var cts in _activeCharges.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }

        _activeCharges.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _uiUpdateAccumulator += frameTime;
        if (_uiUpdateAccumulator < UiUpdateInterval)
            return;

        _uiUpdateAccumulator = 0f;

        Dictionary<NetEntity, string>? sharedStations = null;
        Dictionary<NetEntity, List<DockingPortState>>? sharedDocks = null;
        Dictionary<MapId, List<(NetEntity Uid, string Label, Box2 WorldAabb)>>? sharedCandidatesByMap = null;

        var query = EntityQueryEnumerator<BluespaceArtilleryConsoleComponent>();
        while (query.MoveNext(out var consoleUid, out var console))
        {
            if (!_ui.IsUiOpen(consoleUid, BluespaceArtilleryConsoleUiKey.Key))
                continue;

            sharedStations ??= BuildAvailableStations();
            sharedDocks ??= _shuttleConsole.GetAllDocks();
            sharedCandidatesByMap ??= new Dictionary<MapId, List<(NetEntity Uid, string Label, Box2 WorldAabb)>>();

            var targetMapId = GetConsoleTargetMapId(consoleUid, console);
            if (!sharedCandidatesByMap.TryGetValue(targetMapId, out var candidates))
            {
                candidates = BuildMapTargetCandidates(targetMapId);
                sharedCandidatesByMap[targetMapId] = candidates;
            }

            UpdateUI((consoleUid, console), sharedStations, candidates, sharedDocks);
        }
    }

    #region Event Handlers

    private void OnConsoleMapInit(Entity<BluespaceArtilleryConsoleComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<DeviceLinkSourceComponent>(ent, out var source))
            return;

        var linkedSinks = _deviceLink.GetLinkedSinks((ent, source), ent.Comp.LinkingPort);
        foreach (var sink in linkedSinks)
        {
            if (TryComp<BluespaceArtilleryComponent>(sink, out var artillery))
            {
                artillery.LinkedConsole = ent;
                ent.Comp.LinkedArtillery = sink;
                UpdateUI(ent);
                break;
            }
        }
    }

    private void OnArtilleryMapInit(Entity<BluespaceArtilleryComponent> ent, ref MapInitEvent args)
    {
        SetArtilleryPowerDraw(ent, ent.Comp.IdlePowerDraw);

        if (!TryComp<DeviceLinkSinkComponent>(ent, out _))
            return;

        var query = EntityQueryEnumerator<DeviceLinkSourceComponent>();
        while (query.MoveNext(out var sourceUid, out var sourceComp))
        {
            var linkedSinks = _deviceLink.GetLinkedSinks((sourceUid, sourceComp), ent.Comp.LinkingPort);
            if (!linkedSinks.Contains(ent))
                continue;

            if (TryComp<BluespaceArtilleryConsoleComponent>(sourceUid, out var console))
            {
                console.LinkedArtillery = ent;
                ent.Comp.LinkedConsole = sourceUid;
                UpdateUI((sourceUid, console));
                break;
            }
        }
    }

    private void OnArtilleryExamined(Entity<BluespaceArtilleryComponent> ent, ref ExaminedEvent args)
    {
        var powered = IsArtilleryPowered(ent);
        var stateText = Loc.GetString(powered
            ? "power-receiver-component-on-examine-powered"
            : "power-receiver-component-on-examine-unpowered");
        args.PushMarkup(Loc.GetString("power-receiver-component-on-examine-main", ("stateText", stateText)));
    }

    private void OnArtilleryNewLink(Entity<BluespaceArtilleryComponent> ent, ref NewLinkEvent args)
    {
        if (args.SinkPort != ent.Comp.LinkingPort || !HasComp<BluespaceArtilleryConsoleComponent>(args.Source))
            return;

        ent.Comp.LinkedConsole = args.Source;
        if (TryComp<BluespaceArtilleryConsoleComponent>(args.Source, out var console))
        {
            console.LinkedArtillery = ent.Owner;
            UpdateUI((args.Source, console));
        }
    }

    private void OnConsoleNewLink(Entity<BluespaceArtilleryConsoleComponent> ent, ref NewLinkEvent args)
    {
        if (args.SourcePort != ent.Comp.LinkingPort || !HasComp<BluespaceArtilleryComponent>(args.Sink))
            return;

        ent.Comp.LinkedArtillery = args.Sink;
        if (TryComp<BluespaceArtilleryComponent>(args.Sink, out var artillery))
        {
            artillery.LinkedConsole = ent.Owner;
            UpdateUI(ent);
        }
    }

    private void OnArtilleryLinkAttempt(Entity<BluespaceArtilleryComponent> ent, ref LinkAttemptEvent args)
    {
        if (ent.Comp.LinkedConsole != null)
            args.Cancel();
    }

    private void OnConsoleLinkAttempt(Entity<BluespaceArtilleryConsoleComponent> ent, ref LinkAttemptEvent args)
    {
        if (ent.Comp.LinkedArtillery != null)
            args.Cancel();
    }

    private void OnArtilleryPortDisconnected(Entity<BluespaceArtilleryComponent> ent, ref PortDisconnectedEvent args)
    {
        if (args.Port != ent.Comp.LinkingPort || ent.Comp.LinkedConsole == null)
            return;

        AbortCharging(ent.Owner, ent.Comp);

        var linkedConsole = ent.Comp.LinkedConsole.Value;
        ent.Comp.LinkedConsole = null;

        if (TryComp<BluespaceArtilleryConsoleComponent>(linkedConsole, out var console))
        {
            console.LinkedArtillery = null;
            UpdateUI((linkedConsole, console));
        }
    }

    private void OnConsolePortDisconnected(Entity<BluespaceArtilleryConsoleComponent> ent, ref PortDisconnectedEvent args)
    {
        if (args.Port != ent.Comp.LinkingPort || ent.Comp.LinkedArtillery == null)
            return;

        if (TryComp<BluespaceArtilleryComponent>(ent.Comp.LinkedArtillery, out var artillery))
        {
            AbortCharging(ent.Comp.LinkedArtillery.Value, artillery);
            artillery.LinkedConsole = null;
        }

        ent.Comp.LinkedArtillery = null;
        UpdateUI(ent);
    }

    private void OnFireMessage(Entity<BluespaceArtilleryConsoleComponent> ent, ref BluespaceArtilleryFireMessage args)
    {
        TryFire(ent, args.Actor);
    }

    private void OnSelectTargetStationMessage(Entity<BluespaceArtilleryConsoleComponent> ent, ref BluespaceArtillerySelectTargetStationMessage args)
    {
        if (!TryGetEntity(args.Station, out var stationUid))
            return;

        TrySelectTargetStation(ent, args.Actor, stationUid.Value);
    }

    private void OnSelectTargetObjectMessage(Entity<BluespaceArtilleryConsoleComponent> ent, ref BluespaceArtillerySelectTargetObjectMessage args)
    {
        EntityUid? targetUid = null;
        if (args.TargetObject != null)
        {
            if (!TryGetEntity(args.TargetObject.Value, out targetUid))
                return;
        }

        TrySelectTargetObject(ent, args.Actor, targetUid);
    }

    private void OnSetCoordsMessage(Entity<BluespaceArtilleryConsoleComponent> ent, ref BluespaceArtillerySetCoordsMessage args)
    {
        TrySetCoords(ent, args.Actor, args.Coordinates);
    }

    private void OnSelectFireModeMessage(Entity<BluespaceArtilleryConsoleComponent> ent, ref BluespaceArtillerySelectFireModeMessage args)
    {
        TrySelectFireMode(ent, args.Actor, args.FireModeIndex);
    }

    private void OnPreviewMessage(Entity<BluespaceArtilleryConsoleComponent> ent, ref BluespaceArtilleryPreviewMessage args)
    {
        TrySetPreview(ent, args.Actor, args.Enabled);
    }

    private void OnAfterActivatableUIOpen(Entity<BluespaceArtilleryConsoleComponent> ent, ref AfterActivatableUIOpenEvent args)
    {
        if (ent.Comp.TargetStation == null || ent.Comp.TargetMapId == null)
            InitTargetStation(ent.Owner, ent.Comp);

        UpdateUI(ent);
    }

    private void OnConsoleShutdown(Entity<BluespaceArtilleryConsoleComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.LinkedArtillery != null && TryComp<BluespaceArtilleryComponent>(ent.Comp.LinkedArtillery.Value, out var artillery))
        {
            AbortCharging(ent.Comp.LinkedArtillery.Value, artillery);
            artillery.LinkedConsole = null;
        }
    }

    private void OnArtilleryShutdown(Entity<BluespaceArtilleryComponent> ent, ref ComponentShutdown args)
    {
        CancelPendingChargeTimer(ent.Owner);
        ent.Comp.IsCharging = false;
        SetArtilleryPowerDraw(ent.Owner, ent.Comp.IdlePowerDraw);

        if (ent.Comp.LinkedConsole != null && TryComp<BluespaceArtilleryConsoleComponent>(ent.Comp.LinkedConsole.Value, out var console))
        {
            console.LinkedArtillery = null;
            UpdateUI((ent.Comp.LinkedConsole.Value, console));
        }
    }

    #endregion

    #region Public API (Try / Can / Do)

    public bool TryFire(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor)
    {
        if (!CanFire(ent, actor))
            return false;

        if (ent.Comp.LinkedArtillery == null ||
            !TryComp<BluespaceArtilleryComponent>(ent.Comp.LinkedArtillery.Value, out var artillery))
            return false;

        LogConsoleAccess(ent, actor);
        DoFire(ent, (ent.Comp.LinkedArtillery.Value, artillery));
        return true;
    }

    public bool CanFire(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, bool quiet = false)
    {
        if (!HasAccess(ent, actor, quiet))
            return false;

        if (ent.Comp.LinkedArtillery == null ||
            !TryComp<BluespaceArtilleryComponent>(ent.Comp.LinkedArtillery.Value, out var artillery))
            return false;

        var artilleryUid = ent.Comp.LinkedArtillery.Value;
        if (artillery.IsCharging)
            return false;

        if (!_powerReceiver.IsPowered(ent.Owner) || !IsArtilleryPowered(artilleryUid))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("bluespace-artillery-no-power"), ent, actor);
            return false;
        }

        if (_timing.CurTime < artillery.NextFireTime)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("bluespace-artillery-on-cooldown"), ent, actor);
            return false;
        }

        if (!TryGetSelectedFireMode(ent.Comp, out _))
            return false;

        return true;
    }

    private void DoFire(Entity<BluespaceArtilleryConsoleComponent> ent, Entity<BluespaceArtilleryComponent> artilleryEnt)
    {
        var console = ent.Comp;
        if (!TryGetSelectedFireMode(console, out var fireMode))
            return;

        var artillery = artilleryEnt.Comp;
        var targetMapId = GetConsoleTargetMapId(ent, console);
        var radarBounds = GetRadarSearchBounds(console);

        if (console.TargetObject != null &&
            IsValidTargetObject(console.TargetObject.Value, targetMapId, radarBounds) &&
            TryGetTargetObjectWorldPosition(console.TargetObject.Value, out var lockedPos))
        {
            console.TargetMapId = lockedPos.MapId;
            console.TargetCoordinates = new ArtilleryVector2(lockedPos.X, lockedPos.Y);
        }
        else if (console.TargetObject != null)
        {
            console.TargetObject = null;
        }

        var lockedTarget = console.TargetObject;
        var fallbackMapId = GetConsoleTargetMapId(ent, console);
        var fallbackCoords = console.TargetCoordinates;

        artillery.IsCharging = true;
        SetArtilleryPowerDraw(artilleryEnt, artillery.ChargePowerDraw);
        UpdateUI(ent);

        SetArtilleryVisualState(artilleryEnt, BluespaceArtilleryVisualState.Charging);

        _audio.PlayPvs(artillery.SectorChargeSound, artilleryEnt,
            AudioParams.Default.WithVolume(1f).WithMaxDistance(10000f));

        _audio.PlayPvs(artillery.ChargeSound, artilleryEnt,
            AudioParams.Default.WithVolume(10f).WithMaxDistance(50f));

        CancelPendingChargeTimer(artilleryEnt.Owner);
        var cts = new CancellationTokenSource();
        _activeCharges[artilleryEnt.Owner] = cts;

        Timer.Spawn(TimeSpan.FromSeconds(artillery.ChargeDuration), () =>
        {
            OnChargeCompleted(ent, artilleryEnt, lockedTarget, fallbackMapId, fallbackCoords, fireMode, cts.Token);
        }, cts.Token);
    }

    public bool TrySelectTargetStation(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, EntityUid stationUid)
    {
        if (!CanSelectTargetStation(ent, actor, stationUid))
            return false;

        LogConsoleAccess(ent, actor);
        DoSelectTargetStation(ent, stationUid);
        return true;
    }

    public bool CanSelectTargetStation(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, EntityUid stationUid, bool quiet = false)
    {
        if (!HasAccess(ent, actor, quiet))
            return false;

        return HasComp<StationDataComponent>(stationUid);
    }

    private void DoSelectTargetStation(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid stationUid)
    {
        if (!TryComp<StationDataComponent>(stationUid, out var data))
            return;

        ent.Comp.TargetStation = stationUid;
        ent.Comp.TargetObject = null;
        var mainGrid = _station.GetLargestGrid((stationUid, data));
        if (mainGrid != null)
        {
            var xform = Transform(mainGrid.Value);
            ent.Comp.TargetMapId = xform.MapID;
            var pos = _transform.GetWorldPosition(mainGrid.Value);
            ent.Comp.TargetCoordinates = new ArtilleryVector2(pos.X, pos.Y);
        }

        UpdateUI(ent);
    }

    public bool TrySetCoords(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, ArtilleryVector2 coordinates)
    {
        if (!CanSetCoords(ent, actor, coordinates))
            return false;

        LogConsoleAccess(ent, actor);
        DoSetCoords(ent, coordinates);
        return true;
    }

    public bool CanSetCoords(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, ArtilleryVector2 coordinates, bool quiet = false)
    {
        if (!HasAccess(ent, actor, quiet))
            return false;

        return float.IsFinite(coordinates.X) && float.IsFinite(coordinates.Y);
    }

    private void DoSetCoords(Entity<BluespaceArtilleryConsoleComponent> ent, ArtilleryVector2 coordinates)
    {
        ent.Comp.TargetObject = null;
        ent.Comp.TargetCoordinates = coordinates;
        UpdateUI(ent);
    }

    public bool TrySetPreview(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, bool enabled)
    {
        if (!CanSetPreview(ent, actor, enabled))
            return false;

        LogConsoleAccess(ent, actor);
        DoSetPreview(ent, enabled);
        return true;
    }

    public bool CanSetPreview(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, bool enabled, bool quiet = false)
    {
        return HasAccess(ent, actor, quiet);
    }

    private void DoSetPreview(Entity<BluespaceArtilleryConsoleComponent> ent, bool enabled)
    {
        ent.Comp.PreviewEnabled = enabled;
        UpdateUI(ent);
    }

    public bool TrySelectFireMode(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, int fireModeIndex)
    {
        if (!CanSelectFireMode(ent, actor, fireModeIndex))
            return false;

        LogConsoleAccess(ent, actor);
        DoSelectFireMode(ent, fireModeIndex);
        return true;
    }

    public bool CanSelectFireMode(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, int fireModeIndex, bool quiet = false)
    {
        if (!HasAccess(ent, actor, quiet))
            return false;

        var modes = GetFireModes(ent.Comp);
        return fireModeIndex >= 0 && fireModeIndex < modes.Count;
    }

    private void DoSelectFireMode(Entity<BluespaceArtilleryConsoleComponent> ent, int fireModeIndex)
    {
        ent.Comp.SelectedFireMode = fireModeIndex;
        UpdateUI(ent);
    }

    public bool TrySelectTargetObject(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, EntityUid? targetUid)
    {
        if (!CanSelectTargetObject(ent, actor, targetUid))
            return false;

        LogConsoleAccess(ent, actor);
        DoSelectTargetObject(ent, targetUid);
        return true;
    }

    public bool CanSelectTargetObject(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid actor, EntityUid? targetUid, bool quiet = false)
    {
        if (!HasAccess(ent, actor, quiet))
            return false;

        if (targetUid == null)
            return true;

        var targetMapId = GetConsoleTargetMapId(ent, ent.Comp);
        var radarBounds = GetRadarSearchBounds(ent.Comp);
        return IsValidTargetObject(targetUid.Value, targetMapId, radarBounds);
    }

    private void DoSelectTargetObject(Entity<BluespaceArtilleryConsoleComponent> ent, EntityUid? targetUid)
    {
        if (targetUid == null)
        {
            ent.Comp.TargetObject = null;
            UpdateUI(ent);
            return;
        }

        if (!TryGetTargetObjectWorldPosition(targetUid.Value, out var targetCoords))
            return;

        ent.Comp.TargetObject = targetUid.Value;
        ent.Comp.TargetMapId = targetCoords.MapId;
        ent.Comp.TargetCoordinates = new ArtilleryVector2(targetCoords.X, targetCoords.Y);
        UpdateUI(ent);
    }

    #endregion

    #region Private Helpers

    private void OnChargeCompleted(
        EntityUid consoleUid,
        EntityUid artilleryUid,
        EntityUid? lockedTarget,
        MapId fallbackMapId,
        ArtilleryVector2 fallbackCoords,
        BluespaceArtilleryFireMode fireMode,
        CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return;

        CancelPendingChargeTimer(artilleryUid, token);

        if (Deleted(artilleryUid) || !TryComp<BluespaceArtilleryComponent>(artilleryUid, out var artillery))
            return;

        if (!artillery.IsCharging || artillery.LinkedConsole != consoleUid)
        {
            artillery.IsCharging = false;
            SetArtilleryPowerDraw(artilleryUid, artillery.IdlePowerDraw);
            SetArtilleryVisualState(artilleryUid, BluespaceArtilleryVisualState.Idle);
            return;
        }

        var poweredDuringCharge = IsArtilleryPowered(artilleryUid);
        SetArtilleryPowerDraw(artilleryUid, artillery.IdlePowerDraw);

        if (!poweredDuringCharge)
        {
            artillery.IsCharging = false;
            SetArtilleryVisualState(artilleryUid, BluespaceArtilleryVisualState.Idle);

            if (!Deleted(consoleUid) && TryComp<BluespaceArtilleryConsoleComponent>(consoleUid, out var abortedConsole))
                UpdateUI((consoleUid, abortedConsole));

            return;
        }

        var message = Loc.GetString(
            "bluespace-artillery-station-announcement",
            ("coords", $"{fallbackCoords.X:F1}, {fallbackCoords.Y:F1}"));

        var announcementColor = new Color(194, 37, 50); // #c22532
        var announcementSound = _audio.ResolveSound(new SoundPathSpecifier("/Audio/_Sunrise/Announcements/sunrise_artillery.ogg"));
        if (announcementSound != null)
            _audioServer.PlayGlobal(announcementSound, Filter.Broadcast(), false, AudioParams.Default.WithVolume(1f));

        _chat.DispatchGlobalAnnouncement(
            message,
            sender: Loc.GetString("bluespace-artillery-cc-sender"),
            colorOverride: announcementColor);

        SetArtilleryVisualState(artilleryUid, BluespaceArtilleryVisualState.Fire);

        Timer.Spawn(TimeSpan.FromSeconds(3.9), () =>
        {
            if (!Deleted(artilleryUid))
                SetArtilleryVisualState(artilleryUid, BluespaceArtilleryVisualState.Idle);
        });

        _audio.PlayPvs(artillery.FireSound, artilleryUid, AudioParams.Default.WithVolume(5f));

        var impactSound = _audio.ResolveSound(artillery.ImpactSound);
        if (impactSound != null)
            _audioServer.PlayGlobal(impactSound, Filter.Broadcast(), false, AudioParams.Default.WithVolume(1f));

        Timer.Spawn(TimeSpan.FromSeconds(artillery.FlightDuration), () =>
        {
            OnImpact(consoleUid, artilleryUid, lockedTarget, fallbackMapId, fallbackCoords, fireMode);
        });
    }

    private void OnImpact(
        EntityUid consoleUid,
        EntityUid artilleryUid,
        EntityUid? lockedTarget,
        MapId fallbackMapId,
        ArtilleryVector2 fallbackCoords,
        BluespaceArtilleryFireMode fireMode)
    {
        MapCoordinates mapCoords;
        if (lockedTarget != null &&
            TryGetTargetObjectWorldPosition(lockedTarget.Value, out var trackedCoords) &&
            trackedCoords.MapId == fallbackMapId)
        {
            mapCoords = trackedCoords;
        }
        else
        {
            mapCoords = new MapCoordinates(
                new Vector2(fallbackCoords.X, fallbackCoords.Y),
                fallbackMapId);
        }

        var explosionProto = GetExplosionPrototype(fireMode.ExplosionType);

        _explosion.QueueExplosion(
            mapCoords,
            explosionProto,
            fireMode.TotalIntensity,
            fireMode.IntensitySlope,
            fireMode.MaxIntensity,
            null,
            fireMode.TileBreakScale,
            fireMode.MaxTileBreak,
            fireMode.CanCreateVacuum);

        if (!Deleted(artilleryUid) && TryComp<BluespaceArtilleryComponent>(artilleryUid, out var artillery))
        {
            artillery.NextFireTime = _timing.CurTime + TimeSpan.FromSeconds(artillery.CooldownDuration);
            artillery.IsCharging = false;
        }

        if (!Deleted(consoleUid) && TryComp<BluespaceArtilleryConsoleComponent>(consoleUid, out var console))
            UpdateUI((consoleUid, console));
    }

    private void AbortCharging(EntityUid artilleryUid, BluespaceArtilleryComponent artillery)
    {
        if (!CancelPendingChargeTimer(artilleryUid))
            return;

        if (!artillery.IsCharging)
            return;

        artillery.IsCharging = false;
        SetArtilleryPowerDraw(artilleryUid, artillery.IdlePowerDraw);
        SetArtilleryVisualState(artilleryUid, BluespaceArtilleryVisualState.Idle);
    }

    private bool CancelPendingChargeTimer(EntityUid artilleryUid, CancellationToken? expectedToken = null)
    {
        if (!_activeCharges.TryGetValue(artilleryUid, out var cts))
            return false;

        if (expectedToken != null && cts.Token != expectedToken.Value)
            return false;

        _activeCharges.Remove(artilleryUid);
        cts.Cancel();
        cts.Dispose();
        return true;
    }

    private bool HasAccess(EntityUid consoleUid, EntityUid actor, bool quiet = false)
    {
        if (_accessReaderQuery.TryComp(consoleUid, out var access) && access.Enabled)
        {
            var accessSources = _accessReader.FindPotentialAccessItems(actor);
            var accessTags = _accessReader.FindAccessTags(actor, accessSources);
            _accessReader.FindStationRecordKeys(actor, out var stationKeys, accessSources);

            if (!_accessReader.IsAllowed(accessTags, stationKeys, consoleUid, access))
            {
                if (!quiet)
                    _popup.PopupEntity(Loc.GetString("bluespace-artillery-no-access"), consoleUid, actor);
                return false;
            }
        }

        return true;
    }

    private void LogConsoleAccess(EntityUid consoleUid, EntityUid actor)
    {
        if (_accessReaderQuery.TryComp(consoleUid, out var access) && access.Enabled)
            _accessReader.IsAllowed(actor, consoleUid, access);
    }

    private bool IsArtilleryPowered(EntityUid artilleryUid)
    {
        if (_powerConsumerQuery.TryComp(artilleryUid, out var powerConsumer))
        {
            return powerConsumer.Net != null &&
                   (powerConsumer.DrawRate <= 0f ||
                    powerConsumer.ReceivedPower >= powerConsumer.DrawRate * 0.99f);
        }

        return _powerReceiver.IsPowered(artilleryUid);
    }

    private void SetArtilleryPowerDraw(EntityUid artilleryUid, float drawRate)
    {
        if (_powerConsumerQuery.TryComp(artilleryUid, out var powerConsumer))
            powerConsumer.DrawRate = drawRate;
    }

    private MapId GetConsoleTargetMapId(EntityUid consoleUid, BluespaceArtilleryConsoleComponent console)
    {
        return console.TargetMapId ?? Transform(consoleUid).MapID;
    }

    private static Box2 GetRadarSearchBounds(BluespaceArtilleryConsoleComponent console)
    {
        var center = new Vector2(console.TargetCoordinates.X, console.TargetCoordinates.Y);
        return new Box2(center - MaxRadarRangeVector, center + MaxRadarRangeVector);
    }

    private bool IsGridWithinRadarBounds(MapGridComponent grid, TransformComponent xform, Box2 radarBounds)
    {
        var worldAabb = _transform.GetWorldMatrix(xform).TransformBox(grid.LocalAABB);
        return worldAabb.Intersects(radarBounds);
    }

    private void CollectGridsWithComponent<TComp>(MapId targetMapId, HashSet<EntityUid> grids) where TComp : IComponent
    {
        var query = EntityQueryEnumerator<TComp, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.Anchored && xform.MapID == targetMapId && xform.GridUid is { } gridUid)
                grids.Add(gridUid);
        }
    }

    private bool HasAnchoredComponentOnGrid<TComp>(EntityUid gridUid) where TComp : IComponent
    {
        var query = EntityQueryEnumerator<TComp, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.Anchored && xform.GridUid == gridUid)
                return true;
        }

        return false;
    }

    private HashSet<EntityUid> BuildShuttleGridSet(MapId targetMapId)
    {
        var shuttleGrids = new HashSet<EntityUid>();
        CollectGridsWithComponent<ShuttleConsoleComponent>(targetMapId, shuttleGrids);
        CollectGridsWithComponent<IFFConsoleComponent>(targetMapId, shuttleGrids);
        CollectGridsWithComponent<ThrusterComponent>(targetMapId, shuttleGrids);
        CollectGridsWithComponent<EmergencyShuttleConsoleComponent>(targetMapId, shuttleGrids);
        return shuttleGrids;
    }

    private bool IsShuttleGrid(EntityUid gridUid, HashSet<EntityUid>? shuttleGrids = null)
    {
        if (_salvageShuttleQuery.HasComp(gridUid) || _arrivalsShuttleQuery.HasComp(gridUid))
            return true;

        if (shuttleGrids != null)
            return shuttleGrids.Contains(gridUid);

        return HasAnchoredComponentOnGrid<ShuttleConsoleComponent>(gridUid) ||
               HasAnchoredComponentOnGrid<IFFConsoleComponent>(gridUid) ||
               HasAnchoredComponentOnGrid<ThrusterComponent>(gridUid) ||
               HasAnchoredComponentOnGrid<EmergencyShuttleConsoleComponent>(gridUid);
    }

    private bool IsAllowedTargetGrid(EntityUid gridUid, IFFComponent? iff, HashSet<EntityUid>? shuttleGrids = null)
    {
        if (_stationMemberQuery.HasComp(gridUid))
            return true;

        // Если IFF-компонент присутствует, уважаем флаги скрытия; если он отсутствует, у шаттлов IFF включён по умолчанию.
        if (iff != null)
            return (iff.Flags & (IFFFlags.HideLabel | IFFFlags.Hide)) == 0;

        return IsShuttleGrid(gridUid, shuttleGrids);
    }

    private bool IsValidTargetObject(EntityUid targetUid, MapId targetMapId, Box2 radarBounds)
    {
        if (targetMapId == MapId.Nullspace || !Exists(targetUid) || Deleted(targetUid))
            return false;

        if (!_gridQuery.TryComp(targetUid, out var grid) || !_fixturesQuery.HasComp(targetUid))
            return false;

        if (!_xformQuery.TryComp(targetUid, out var xform) || xform.MapID != targetMapId)
            return false;

        if (!_physicsQuery.TryComp(targetUid, out var body))
            return false;

        if (!IsGridWithinRadarBounds(grid, xform, radarBounds))
            return false;

        _iffQuery.TryComp(targetUid, out var iff);
        if (!_shuttle.CanDraw(targetUid, body, iff))
            return false;

        return IsAllowedTargetGrid(targetUid, iff);
    }

    private bool TryGetTargetObjectWorldPosition(EntityUid targetUid, out MapCoordinates mapCoords)
    {
        mapCoords = MapCoordinates.Nullspace;
        if (!Exists(targetUid) || Deleted(targetUid))
            return false;

        if (!_xformQuery.TryComp(targetUid, out var xform) || xform.MapID == MapId.Nullspace)
            return false;

        var localCenter = _physicsQuery.TryComp(targetUid, out var body)
            ? body.LocalCenter
            : Vector2.Zero;
        var worldPos = Vector2.Transform(localCenter, _transform.GetWorldMatrix(xform));
        mapCoords = new MapCoordinates(worldPos, xform.MapID);
        return true;
    }

    private void SetArtilleryVisualState(EntityUid uid, BluespaceArtilleryVisualState state)
    {
        _appearance.SetData(uid, BluespaceArtilleryVisuals.VisualState, state);
    }

    private void InitTargetStation(EntityUid uid, BluespaceArtilleryConsoleComponent comp)
    {
        var ownMapId = Transform(uid).MapID;

        foreach (var station in _station.GetStations())
        {
            if (TryComp<StationDataComponent>(station, out var data))
            {
                var mainGrid = _station.GetLargestGrid((station, data));
                if (mainGrid != null)
                {
                    var xform = Transform(mainGrid.Value);
                    if (xform.MapID != ownMapId || comp.TargetMapId == null)
                    {
                        comp.TargetStation = station;
                        comp.TargetMapId = xform.MapID;
                        if (comp.TargetCoordinates.Equals(ArtilleryVector2.Zero))
                        {
                            var pos = _transform.GetWorldPosition(mainGrid.Value);
                            comp.TargetCoordinates = new ArtilleryVector2(pos.X, pos.Y);
                        }

                        if (xform.MapID != ownMapId)
                            break;
                    }
                }
            }
        }
    }

    private string GetExplosionPrototype(string type)
    {
        if (_prototypeManager.TryIndex<ExplosionPrototype>(type, out _))
            return type;

        return ExplosionSystem.DefaultExplosionPrototypeId;
    }

    private Dictionary<NetEntity, string> BuildAvailableStations()
    {
        var availableStations = new Dictionary<NetEntity, string>();
        foreach (var stationUid in _station.GetStations())
        {
            var name = MetaData(stationUid).EntityName;
            if (string.IsNullOrWhiteSpace(name))
                name = Loc.GetString("station-name-default");
            availableStations[GetNetEntity(stationUid)] = name;
        }

        return availableStations;
    }

    private List<(NetEntity Uid, string Label, Box2 WorldAabb)> BuildMapTargetCandidates(MapId targetMapId)
    {
        var candidates = new List<(NetEntity Uid, string Label, Box2 WorldAabb)>();
        if (targetMapId == MapId.Nullspace)
            return candidates;

        var shuttleGrids = BuildShuttleGridSet(targetMapId);
        var gridQuery = EntityQueryEnumerator<MapGridComponent, TransformComponent, PhysicsComponent, FixturesComponent>();
        while (gridQuery.MoveNext(out var gridUid, out var grid, out var gridXform, out var gridBody, out _))
        {
            if (gridXform.MapID != targetMapId)
                continue;

            _iffQuery.TryComp(gridUid, out var iff);
            if (!_shuttle.CanDraw(gridUid, gridBody, iff) || !IsAllowedTargetGrid(gridUid, iff, shuttleGrids))
                continue;

            var label = _shuttle.GetIFFLabel(gridUid, self: false, iff);
            if (string.IsNullOrWhiteSpace(label))
                label = MetaData(gridUid).EntityName;
            if (string.IsNullOrWhiteSpace(label))
                label = Loc.GetString("shuttle-console-unknown");

            var worldAabb = _transform.GetWorldMatrix(gridXform).TransformBox(grid.LocalAABB);
            candidates.Add((GetNetEntity(gridUid), label, worldAabb));
        }

        return candidates;
    }

    private Dictionary<NetEntity, string> BuildAvailableTargets(
        MapId targetMapId,
        Box2 radarBounds,
        List<(NetEntity Uid, string Label, Box2 WorldAabb)>? candidates = null)
    {
        candidates ??= BuildMapTargetCandidates(targetMapId);

        var availableTargets = new Dictionary<NetEntity, string>();
        foreach (var (uid, label, worldAabb) in candidates)
        {
            if (worldAabb.Intersects(radarBounds))
                availableTargets[uid] = label;
        }

        return availableTargets;
    }

    private void UpdateUI(
        Entity<BluespaceArtilleryConsoleComponent> ent,
        Dictionary<NetEntity, string>? availableStations = null,
        List<(NetEntity Uid, string Label, Box2 WorldAabb)>? targetCandidates = null,
        Dictionary<NetEntity, List<DockingPortState>>? docks = null)
    {
        var consoleUid = ent.Owner;
        var console = ent.Comp;

        bool isLinked = false;
        bool isArtilleryPowered = false;
        bool isCharging = false;
        bool isOnCooldown = false;
        float cooldownRemaining = 0f;

        if (console.LinkedArtillery != null && TryComp<BluespaceArtilleryComponent>(console.LinkedArtillery.Value, out var artillery))
        {
            isLinked = true;
            isArtilleryPowered = IsArtilleryPowered(console.LinkedArtillery.Value);
            isCharging = artillery.IsCharging;
            isOnCooldown = !artillery.IsCharging && _timing.CurTime < artillery.NextFireTime;

            if (isOnCooldown)
            {
                var diff = artillery.NextFireTime - _timing.CurTime;
                cooldownRemaining = (float)diff.TotalSeconds;
            }
        }

        var targetMapId = GetConsoleTargetMapId(consoleUid, console);
        var radarBounds = GetRadarSearchBounds(console);

        if (console.TargetObject != null)
        {
            if (IsValidTargetObject(console.TargetObject.Value, targetMapId, radarBounds) &&
                TryGetTargetObjectWorldPosition(console.TargetObject.Value, out var trackedCoords))
            {
                console.TargetMapId = trackedCoords.MapId;
                console.TargetCoordinates = new ArtilleryVector2(trackedCoords.X, trackedCoords.Y);
                radarBounds = GetRadarSearchBounds(console);
            }
            else
            {
                console.TargetObject = null;
            }
        }

        availableStations ??= BuildAvailableStations();
        var availableTargets = BuildAvailableTargets(targetMapId, radarBounds, targetCandidates);

        NetEntity? selectedStation = console.TargetStation != null && Exists(console.TargetStation.Value)
            ? GetNetEntity(console.TargetStation.Value)
            : null;

        NetEntity? selectedTarget = console.TargetObject != null && Exists(console.TargetObject.Value)
            ? GetNetEntity(console.TargetObject.Value)
            : null;

        NavInterfaceState? navState = null;
        var mapUid = _mapSystem.GetMapOrInvalid(targetMapId);

        if (mapUid != EntityUid.Invalid)
        {
            var centerCoords = new EntityCoordinates(mapUid, new Vector2(console.TargetCoordinates.X, console.TargetCoordinates.Y));
            docks ??= _shuttleConsole.GetAllDocks();
            navState = new NavInterfaceState(512f, GetNetCoordinates(centerCoords), Angle.Zero, docks);
            navState.RotateWithEntity = false;
        }

        var fireModes = new List<BluespaceArtilleryFireMode>(GetFireModes(console));
        var selectedFireMode = fireModes.Count > 0
            ? Math.Clamp(console.SelectedFireMode, 0, fireModes.Count - 1)
            : 0;

        var state = new BluespaceArtilleryConsoleBoundUserInterfaceState(
            console.TargetCoordinates,
            fireModes,
            selectedFireMode,
            console.PreviewEnabled,
            isLinked,
            isArtilleryPowered,
            isCharging,
            isOnCooldown,
            cooldownRemaining,
            availableStations,
            selectedStation,
            availableTargets,
            selectedTarget,
            navState
        );

        _ui.SetUiState(consoleUid, BluespaceArtilleryConsoleUiKey.Key, state);
    }

    #endregion
}
