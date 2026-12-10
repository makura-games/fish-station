using Content.Server.Medical.CrewMonitoring;
using Content.Server.SurveillanceCamera;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.SurveillanceCamera;
using Content.Shared.SurveillanceCamera.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem
{
    private static readonly HashSet<EntityUid> EmptyViewerSet = new();

    private readonly Dictionary<(EntityUid Camera, EntityUid Player), CameraViewerLease> _cameraViewerLeases = new();
    private Dictionary<uint, ProtoId<DeviceFrequencyPrototype>>? _frequencyLookup;

    private sealed class CameraViewerLease(ICommonSession? session)
    {
        public readonly HashSet<EntityUid> Consoles = new();
        public ICommonSession? Session = session;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs ev)
    {
        if (ev.WasModified<DeviceFrequencyPrototype>())
            _frequencyLookup = null;
    }

    private void OnSwitchCameraMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorSwitchCameraBuiMsg args)
    {
        TrySwitchCamera(ent, args.Actor, args.Address, args.Subnet);
    }

    private void OnSelectSubnetMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorSelectSubnetBuiMsg args)
    {
        TrySelectSubnet(ent, args.Actor, args.Subnet);
    }

    private void OnDisconnectCameraMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorDisconnectCameraBuiMsg args)
    {
        TryDisconnectCamera(ent, args.Actor);
    }

    private void OnRefreshMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorRefreshBuiMsg args)
    {
        TryRefreshUi(ent, args.Actor);
    }

    private void OnSurveillanceCameraDeactivate(Entity<ObrNadzorConsoleComponent> ent, ref SurveillanceCameraDeactivateEvent args)
    {
        if (ent.Comp.ActiveCamera != args.Camera)
            return;

        DisconnectCamera(ent, refreshUi: true);
    }

    public bool CanControlConsole(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!ent.Comp.SessionActive || ent.Comp.TargetStation == null)
            return false;

        return HasConsoleAccess(ent, actor);
    }

    public bool CanDisconnectCamera(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        return CanControlConsole(ent, actor);
    }

    public bool TryDisconnectCamera(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!CanDisconnectCamera(ent, actor))
            return false;

        DisconnectCamera(ent, refreshUi: true);
        return true;
    }

    public bool CanRefreshUi(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        return CanControlConsole(ent, actor);
    }

    public bool TryRefreshUi(Entity<ObrNadzorConsoleComponent> ent, EntityUid actor)
    {
        if (!CanRefreshUi(ent, actor))
            return false;

        RefreshUiState(ent);
        return true;
    }

    public bool CanSelectSubnet(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        ProtoId<DeviceFrequencyPrototype> subnet)
    {
        if (!CanControlConsole(ent, actor))
            return false;

        if (ent.Comp.TargetStation is not { } targetStation || !Exists(targetStation))
            return false;

        return HasOperationalCameraInSubnet(targetStation, subnet);
    }

    public bool TrySelectSubnet(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        ProtoId<DeviceFrequencyPrototype> subnet)
    {
        if (!CanSelectSubnet(ent, actor, subnet))
        {
            if (CanControlConsole(ent, actor))
                RefreshUiState(ent);
            return false;
        }

        if (ent.Comp.ActiveSubnet == subnet)
            return true;

        DisconnectCamera(ent, refreshUi: false);
        ent.Comp.ActiveSubnet = subnet;
        RefreshUiState(ent);
        return true;
    }

    public bool CanSwitchCamera(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        string address,
        ProtoId<DeviceFrequencyPrototype>? subnet,
        out EntityUid cameraUid,
        out ProtoId<DeviceFrequencyPrototype>? cameraSubnet)
    {
        cameraUid = default;
        cameraSubnet = null;

        if (!CanControlConsole(ent, actor))
            return false;

        if (ent.Comp.TargetStation is not { } targetStation || !Exists(targetStation))
            return false;

        if (string.IsNullOrEmpty(address))
            return false;

        if (!TryFindStationCameraByAddress(
                targetStation,
                address,
                subnet ?? ent.Comp.ActiveSubnet,
                strictSubnet: subnet != null,
                out cameraUid,
                out var cameraComp,
                out cameraSubnet))
        {
            return false;
        }

        return IsCameraOperational(cameraUid, cameraComp);
    }

    public bool TrySwitchCamera(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        string address,
        ProtoId<DeviceFrequencyPrototype>? subnet = null)
    {
        if (!CanSwitchCamera(ent, actor, address, subnet, out var cameraUid, out var cameraSubnet))
            return false;

        if (subnet != null)
            ent.Comp.ActiveSubnet = subnet;
        else if (cameraSubnet != null)
            ent.Comp.ActiveSubnet = cameraSubnet;

        var oldCamera = ent.Comp.ActiveCamera;
        if (oldCamera == cameraUid)
        {
            ent.Comp.ActiveCameraAddress = address;
            RefreshUiState(ent);
            return true;
        }

        if (oldCamera != null && Exists(oldCamera.Value))
        {
            foreach (var viewer in ent.Comp.ActiveViewers)
            {
                ReleaseCameraLease(ent.Owner, oldCamera.Value, viewer);
            }

            _surveillanceCameras.RemoveActiveViewers(oldCamera.Value, EmptyViewerSet, ent.Owner);
        }

        foreach (var viewer in ent.Comp.ActiveViewers)
        {
            AcquireCameraLease(ent.Owner, cameraUid, viewer);
        }

        ent.Comp.ActiveCamera = cameraUid;
        ent.Comp.ActiveCameraAddress = address;
        RefreshUiState(ent);
        return true;
    }

    private void DisconnectCamera(Entity<ObrNadzorConsoleComponent> ent, bool refreshUi)
    {
        if (ent.Comp.ActiveCamera is { } activeCam && Exists(activeCam))
        {
            foreach (var viewer in ent.Comp.ActiveViewers)
            {
                ReleaseCameraLease(ent.Owner, activeCam, viewer);
            }

            _surveillanceCameras.RemoveActiveViewers(activeCam, EmptyViewerSet, ent.Owner);
        }

        ent.Comp.ActiveCamera = null;
        ent.Comp.ActiveCameraAddress = string.Empty;

        if (refreshUi && Exists(ent.Owner) && !Terminating(ent.Owner))
            RefreshUiState(ent);
    }

    private void SyncOpenUiViewers(Entity<ObrNadzorConsoleComponent> ent)
    {
        foreach (var viewer in _ui.GetActors(ent.Owner, ObrNadzorUiKey.Key))
        {
            AddViewer(ent, viewer);
        }
    }

    private void AddViewer(Entity<ObrNadzorConsoleComponent> ent, EntityUid player)
    {
        if (!ent.Comp.SessionActive)
            return;

        if (!ent.Comp.ActiveViewers.Add(player))
            return;

        if (ent.Comp.ActiveCamera is { } activeCam && Exists(activeCam))
            AcquireCameraLease(ent.Owner, activeCam, player);
    }

    private void RemoveViewer(Entity<ObrNadzorConsoleComponent> ent, EntityUid player, ICommonSession? sessionOverride = null)
    {
        if (!ent.Comp.ActiveViewers.Remove(player))
            return;

        if (ent.Comp.ActiveCamera is { } activeCam && Exists(activeCam))
        {
            ReleaseCameraLease(ent.Owner, activeCam, player, sessionOverride);
            if (ent.Comp.ActiveViewers.Count == 0)
                _surveillanceCameras.RemoveActiveViewers(activeCam, EmptyViewerSet, ent.Owner);
        }
    }

    private void ClearAllViewers(Entity<ObrNadzorConsoleComponent> ent)
    {
        if (ent.Comp.ActiveViewers.Count == 0)
            return;

        if (ent.Comp.ActiveCamera is { } activeCam && Exists(activeCam))
        {
            foreach (var viewer in ent.Comp.ActiveViewers)
            {
                ReleaseCameraLease(ent.Owner, activeCam, viewer);
            }

            _surveillanceCameras.RemoveActiveViewers(activeCam, EmptyViewerSet, ent.Owner);
        }

        ent.Comp.ActiveViewers.Clear();
    }

    private void AcquireCameraLease(EntityUid console, EntityUid camera, EntityUid player)
    {
        var session = _actorQuery.TryComp(player, out var actor) ? actor.PlayerSession : null;
        var key = (camera, player);
        if (!_cameraViewerLeases.TryGetValue(key, out var lease))
        {
            lease = new CameraViewerLease(session);
            _cameraViewerLeases[key] = lease;
        }
        else
        {
            lease.Consoles.RemoveWhere(id => !Exists(id) || Terminating(id));
            if (session != null)
                lease.Session = session;
        }

        lease.Consoles.Add(console);

        // Регистрируем консоль в ActiveMonitors (для визуалов InUse и SurveillanceCameraDeactivateEvent),
        // а PVS-подпиской управляем напрямую по ICommonSession через ViewSubscriberSystem.
        _surveillanceCameras.AddActiveViewers(camera, EmptyViewerSet, console);
        if (session != null)
            _viewSubscriber.AddViewSubscriber(camera, session);
    }

    private void ReleaseCameraLease(
        EntityUid console,
        EntityUid camera,
        EntityUid player,
        ICommonSession? sessionOverride = null)
    {
        var key = (camera, player);
        ICommonSession? session = sessionOverride;
        if (_cameraViewerLeases.TryGetValue(key, out var lease))
        {
            session ??= lease.Session;
            lease.Consoles.Remove(console);
            lease.Consoles.RemoveWhere(id => !Exists(id) || Terminating(id));
            if (lease.Consoles.Count > 0)
                return;

            _cameraViewerLeases.Remove(key);
        }

        if (session == null && _actorQuery.TryComp(player, out var actor))
            session = actor.PlayerSession;

        if (session == null)
            return;

        if (HasOtherActiveSessionLease(camera, session)
            || IsCameraViewedByRegularMonitor(camera, player, session))
        {
            return;
        }

        _viewSubscriber.RemoveViewSubscriber(camera, session);
    }

    private bool HasOtherActiveSessionLease(EntityUid camera, ICommonSession? session)
    {
        if (session == null)
            return false;

        foreach (var ((leaseCam, _), lease) in _cameraViewerLeases)
        {
            if (leaseCam != camera || lease.Session != session)
                continue;

            lease.Consoles.RemoveWhere(id => !Exists(id) || Terminating(id));
            if (lease.Consoles.Count > 0)
                return true;
        }

        return false;
    }

    private bool IsCameraViewedByRegularMonitor(EntityUid camera, EntityUid player, ICommonSession? session)
    {
        var query = AllEntityQuery<SurveillanceCameraMonitorComponent>();
        while (query.MoveNext(out var monitorUid, out var monitorComp))
        {
            if (monitorComp.ActiveCamera != camera)
                continue;

            foreach (var viewer in _ui.GetActors(monitorUid, SurveillanceCameraMonitorUiKey.Key))
            {
                if (viewer == player)
                    return true;

                if (session != null
                    && _actorQuery.TryComp(viewer, out var viewerActor)
                    && viewerActor.PlayerSession == session)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool HasOperationalCameraInSubnet(EntityUid targetStation, ProtoId<DeviceFrequencyPrototype> subnet)
    {
        var query = AllEntityQuery<SurveillanceCameraComponent, DeviceNetworkComponent>();
        while (query.MoveNext(out var camUid, out var camComp, out var devNet))
        {
            if (!IsCameraOperational(camUid, camComp))
                continue;

            if (_station.GetOwningStation(camUid) != targetStation)
                continue;

            if (ResolveCameraSubnet(devNet) == subnet)
                return true;
        }

        return false;
    }

    private ProtoId<DeviceFrequencyPrototype>? ResolveCameraSubnet(DeviceNetworkComponent devNet)
    {
        if (devNet.ReceiveFrequencyId != null)
            return devNet.ReceiveFrequencyId;

        if (devNet.ReceiveFrequency is not { } numericFreq)
            return null;

        if (_frequencyLookup == null)
        {
            var lookup = new Dictionary<uint, ProtoId<DeviceFrequencyPrototype>>();
            foreach (var proto in _proto.EnumeratePrototypes<DeviceFrequencyPrototype>())
            {
                lookup.TryAdd(proto.Frequency, proto.ID);
            }

            _frequencyLookup = lookup;
        }

        return _frequencyLookup.TryGetValue(numericFreq, out var protoId)
            ? (ProtoId<DeviceFrequencyPrototype>?) protoId
            : null;
    }

    private void CollectStationCameras(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid targetStation,
        HashSet<ProtoId<DeviceFrequencyPrototype>> subnets,
        Dictionary<string, string> cameras)
    {
        var query = AllEntityQuery<SurveillanceCameraComponent, DeviceNetworkComponent, TransformComponent>();
        while (query.MoveNext(out var camUid, out var camComp, out var devNet, out _))
        {
            if (!IsCameraOperational(camUid, camComp))
                continue;

            if (_station.GetOwningStation(camUid) != targetStation)
                continue;

            if (ResolveCameraSubnet(devNet) is not { } freqId)
                continue;

            subnets.Add(freqId);
        }

        if (ent.Comp.ActiveSubnet == null || !subnets.Contains(ent.Comp.ActiveSubnet.Value))
        {
            ent.Comp.ActiveSubnet = subnets.Count > 0
                ? (ProtoId<DeviceFrequencyPrototype>?) GetFirstSortedSubnet(subnets)
                : null;
        }

        if (ent.Comp.ActiveSubnet is not { } activeSubnet)
            return;

        var camQuery = AllEntityQuery<SurveillanceCameraComponent, DeviceNetworkComponent, TransformComponent>();
        while (camQuery.MoveNext(out var camUid, out var camComp, out var devNet, out _))
        {
            if (!IsCameraOperational(camUid, camComp))
                continue;

            if (_station.GetOwningStation(camUid) != targetStation)
                continue;

            if (ResolveCameraSubnet(devNet) != activeSubnet)
                continue;

            if (string.IsNullOrEmpty(devNet.Address))
                continue;

            var name = camComp.UseEntityNameAsCameraId ? MetaData(camUid).EntityName : camComp.CameraId;
            cameras.TryAdd(devNet.Address, name);
        }
    }

    private static ProtoId<DeviceFrequencyPrototype> GetFirstSortedSubnet(HashSet<ProtoId<DeviceFrequencyPrototype>> subnets)
    {
        ProtoId<DeviceFrequencyPrototype> best = default;
        var hasBest = false;
        foreach (var subnet in subnets)
        {
            if (!hasBest || string.CompareOrdinal(subnet.Id, best.Id) < 0)
            {
                best = subnet;
                hasBest = true;
            }
        }

        return best;
    }

    private bool TryFindStationCameraByAddress(
        EntityUid targetStation,
        string address,
        ProtoId<DeviceFrequencyPrototype>? preferredSubnet,
        bool strictSubnet,
        out EntityUid cameraUid,
        out SurveillanceCameraComponent cameraComp,
        out ProtoId<DeviceFrequencyPrototype>? subnet)
    {
        cameraUid = default;
        cameraComp = default!;
        subnet = null;

        EntityUid? fallbackUid = null;
        SurveillanceCameraComponent? fallbackComp = null;
        ProtoId<DeviceFrequencyPrototype>? fallbackSubnet = null;

        var query = AllEntityQuery<SurveillanceCameraComponent, DeviceNetworkComponent>();
        while (query.MoveNext(out var uid, out var cam, out var devNet))
        {
            if (devNet.Address != address)
                continue;

            if (_station.GetOwningStation(uid) != targetStation)
                continue;

            var camSubnet = ResolveCameraSubnet(devNet);
            if (preferredSubnet != null)
            {
                if (camSubnet == preferredSubnet)
                {
                    cameraUid = uid;
                    cameraComp = cam;
                    subnet = camSubnet;
                    return true;
                }

                if (strictSubnet)
                    continue;
            }

            if (fallbackUid == null)
            {
                fallbackUid = uid;
                fallbackComp = cam;
                fallbackSubnet = camSubnet;
                if (preferredSubnet == null)
                    break;
            }
        }

        if (fallbackUid != null && fallbackComp != null)
        {
            cameraUid = fallbackUid.Value;
            cameraComp = fallbackComp;
            subnet = fallbackSubnet;
            return true;
        }

        return false;
    }

    private bool IsCameraOperational(EntityUid cameraUid, SurveillanceCameraComponent camComp)
    {
        if (!camComp.Active)
            return false;

        if (_powerReceiverQuery.TryComp(cameraUid, out var power) && !power.Powered)
            return false;

        return true;
    }

    private List<SuitSensorStatus> CollectStationCrewSensors(EntityUid targetStation, out bool hasServer)
    {
        hasServer = false;
        var result = new List<SuitSensorStatus>();
        var seen = new HashSet<NetEntity>();

        var query = AllEntityQuery<CrewMonitoringServerComponent>();
        while (query.MoveNext(out var serverUid, out var serverComp))
        {
            if (_station.GetOwningStation(serverUid) != targetStation)
                continue;

            if (!_singletonServer.IsActiveServer(serverUid))
                continue;

            hasServer = true;
            foreach (var status in serverComp.SensorStatus.Values)
            {
                if (seen.Add(status.SuitSensorUid))
                    result.Add(status);
            }
        }

        return result;
    }

    private void GrantRadioInterception(EntityUid uid, EntityUid targetStation, Entity<ObrNadzorConsoleComponent> console)
    {
        var op = EnsureComp<ObrNadzorOperatorComponent>(uid);
        op.Console = console;
        op.TargetStation = targetStation;

        // Прослушивание только станционных каналов как у ИИ без добавления IntrinsicRadioTransmitterComponent.
        op.HadIntrinsicRadioReceiver = _intrinsicRadioReceiverQuery.HasComp(uid);
        if (!op.HadIntrinsicRadioReceiver)
            EnsureComp<IntrinsicRadioReceiverComponent>(uid);

        op.ObservedChannels = new HashSet<ProtoId<RadioChannelPrototype>>(console.Comp.ObservedRadioChannels);

        op.HadActiveRadio = _activeRadioQuery.TryComp(uid, out var activeRadio);
        if (activeRadio != null)
        {
            op.PreviousChannels = new HashSet<ProtoId<RadioChannelPrototype>>(activeRadio.Channels);
            op.PreviousReceiveAllChannels = activeRadio.ReceiveAllChannels;
            op.PreviousGlobalReceive = activeRadio.GlobalReceive;
        }
        else
        {
            op.PreviousChannels.Clear();
            op.PreviousReceiveAllChannels = false;
            op.PreviousGlobalReceive = false;
            activeRadio = EnsureComp<ActiveRadioComponent>(uid);
        }

        activeRadio.Channels.UnionWith(op.ObservedChannels);
        activeRadio.GlobalReceive = true;
        Dirty(uid, activeRadio);
        Dirty(uid, op);
    }

    private void RevokeRadioInterception(EntityUid uid)
    {
        if (!_operatorQuery.TryComp(uid, out var op))
            return;

        if (!op.HadActiveRadio)
        {
            RemCompDeferred<ActiveRadioComponent>(uid);
        }
        else if (_activeRadioQuery.TryComp(uid, out var activeRadio))
        {
            activeRadio.Channels.Clear();
            activeRadio.Channels.UnionWith(op.PreviousChannels);
            activeRadio.ReceiveAllChannels = op.PreviousReceiveAllChannels;
            activeRadio.GlobalReceive = op.PreviousGlobalReceive;
            Dirty(uid, activeRadio);
        }

        if (!op.HadIntrinsicRadioReceiver)
            RemCompDeferred<IntrinsicRadioReceiverComponent>(uid);

        RemCompDeferred<ObrNadzorOperatorComponent>(uid);
    }
}
