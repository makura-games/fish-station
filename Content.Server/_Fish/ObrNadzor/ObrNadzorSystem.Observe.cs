using Content.Server.Medical.CrewMonitoring;
using Content.Server.SurveillanceCamera;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.SurveillanceCamera.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.ObrNadzor;

public sealed partial class ObrNadzorSystem
{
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
        if (!CanControlConsole(ent, args.Actor))
            return;

        DisconnectCamera(ent, refreshUi: true);
    }

    private void OnRefreshMsg(Entity<ObrNadzorConsoleComponent> ent, ref ObrNadzorRefreshBuiMsg args)
    {
        if (!CanControlConsole(ent, args.Actor))
            return;

        RefreshUiState(ent);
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

        return actor == ent.Comp.OperatorBody || HasConsoleAccess(ent, actor);
    }

    public bool TrySelectSubnet(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        ProtoId<DeviceFrequencyPrototype> subnet)
    {
        if (!CanControlConsole(ent, actor))
            return false;

        if (ent.Comp.ActiveSubnet == subnet)
            return true;

        DisconnectCamera(ent, refreshUi: false);
        ent.Comp.ActiveSubnet = subnet;
        RefreshUiState(ent);
        return true;
    }

    public bool TrySwitchCamera(
        Entity<ObrNadzorConsoleComponent> ent,
        EntityUid actor,
        string address,
        ProtoId<DeviceFrequencyPrototype>? subnet = null)
    {
        if (!CanControlConsole(ent, actor))
            return false;

        if (ent.Comp.TargetStation is not { } targetStation || !Exists(targetStation))
            return false;

        if (string.IsNullOrEmpty(address))
            return false;

        if (!TryFindStationCameraByAddress(targetStation, address, out var cameraUid, out var cameraComp, out var cameraSubnet))
            return false;

        if (!IsCameraOperational(cameraUid, cameraComp))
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
            _surveillanceCameras.SwitchActiveViewers(oldCamera.Value, cameraUid, ent.Comp.ActiveViewers, ent.Owner);
        }
        else
        {
            _surveillanceCameras.AddActiveViewers(cameraUid, ent.Comp.ActiveViewers, ent.Owner);
        }

        ent.Comp.ActiveCamera = cameraUid;
        ent.Comp.ActiveCameraAddress = address;
        RefreshUiState(ent);
        return true;
    }

    private void DisconnectCamera(Entity<ObrNadzorConsoleComponent> ent, bool refreshUi)
    {
        if (ent.Comp.ActiveCamera is { } activeCam && Exists(activeCam))
            _surveillanceCameras.RemoveActiveViewers(activeCam, ent.Comp.ActiveViewers, ent.Owner);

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

        if (ent.Comp.TargetStation is { } station
            && Exists(station)
            && _station.GetLargestGrid(station) is { } grid
            && Exists(grid))
        {
            ent.Comp.PvsOverrideGrid = grid;
            if (_actorQuery.TryComp(player, out var actor))
                _pvsOverride.AddSessionOverride(grid, actor.PlayerSession);
        }

        if (ent.Comp.ActiveCamera is { } activeCam && Exists(activeCam))
            _surveillanceCameras.AddActiveViewer(activeCam, player, ent.Owner);
    }

    private void RemoveViewer(Entity<ObrNadzorConsoleComponent> ent, EntityUid player, ICommonSession? sessionOverride = null)
    {
        if (!ent.Comp.ActiveViewers.Remove(player))
            return;

        var session = sessionOverride;
        if (session == null && _actorQuery.TryComp(player, out var actor))
            session = actor.PlayerSession;

        if (session != null && ent.Comp.PvsOverrideGrid is { } grid && Exists(grid))
            _pvsOverride.RemoveSessionOverride(grid, session);

        if (ent.Comp.ActiveCamera is { } activeCam && Exists(activeCam))
            _surveillanceCameras.RemoveActiveViewer(activeCam, player);
    }

    private void ClearAllViewers(Entity<ObrNadzorConsoleComponent> ent)
    {
        if (ent.Comp.ActiveViewers.Count == 0)
        {
            ent.Comp.PvsOverrideGrid = null;
            return;
        }

        var grid = ent.Comp.PvsOverrideGrid;
        foreach (var viewer in ent.Comp.ActiveViewers)
        {
            if (grid != null && Exists(grid.Value) && _actorQuery.TryComp(viewer, out var actor))
                _pvsOverride.RemoveSessionOverride(grid.Value, actor.PlayerSession);
        }

        ent.Comp.ActiveViewers.Clear();
        ent.Comp.PvsOverrideGrid = null;
    }

    private void UpdatePvsOverrideGrid(Entity<ObrNadzorConsoleComponent> ent, EntityUid newGrid)
    {
        if (ent.Comp.PvsOverrideGrid == newGrid)
            return;

        var oldGrid = ent.Comp.PvsOverrideGrid;
        foreach (var viewer in ent.Comp.ActiveViewers)
        {
            if (!_actorQuery.TryComp(viewer, out var actor))
                continue;

            if (oldGrid != null && Exists(oldGrid.Value))
                _pvsOverride.RemoveSessionOverride(oldGrid.Value, actor.PlayerSession);

            _pvsOverride.AddSessionOverride(newGrid, actor.PlayerSession);
        }

        ent.Comp.PvsOverrideGrid = newGrid;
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

            if (devNet.ReceiveFrequencyId is not { } freqId)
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

            if (devNet.ReceiveFrequencyId != activeSubnet)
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
        out EntityUid cameraUid,
        out SurveillanceCameraComponent cameraComp,
        out ProtoId<DeviceFrequencyPrototype>? subnet)
    {
        cameraUid = default;
        cameraComp = default!;
        subnet = null;

        var query = AllEntityQuery<SurveillanceCameraComponent, DeviceNetworkComponent>();
        while (query.MoveNext(out var uid, out var cam, out var devNet))
        {
            if (devNet.Address != address)
                continue;

            if (_station.GetOwningStation(uid) != targetStation)
                continue;

            cameraUid = uid;
            cameraComp = cam;
            subnet = devNet.ReceiveFrequencyId;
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
