using Content.Client._Starlight;
using Content.Client.Eye;
using Content.Client.SurveillanceCamera;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.DeviceNetwork;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._Fish.ObrNadzor;

[UsedImplicitly]
public sealed class ObrNadzorBoundUserInterface : BoundUserInterface
{
    private readonly EyeLerpingSystem _eyeLerpingSystem;
    private readonly SurveillanceCameraMonitorSystem _cameraMonitorSystem;

    private ObrNadzorWindow? _window;
    private ObrNadzorConfirmWindow? _confirm;
    private int? _selectedStationId;
    private EntityUid? _currentCamera;

    public ObrNadzorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _eyeLerpingSystem = EntMan.System<EyeLerpingSystem>();
        _cameraMonitorSystem = EntMan.System<SurveillanceCameraMonitorSystem>();
    }

    protected override void Open()
    {
        base.Open();
        UpdateState(State);
    }

    protected override void UpdateState(BoundUserInterfaceState? state)
    {
        if (state is ObrNadzorBuiState s)
            Update(s);
    }

    private void Update(ObrNadzorBuiState state)
    {
        TryInitWindow();
        if (_window == null)
            return;

        _window.SetupPanel.Visible = !state.SessionActive;
        _window.SessionPanel.Visible = state.SessionActive;

        if (!state.SessionActive)
        {
            ClearActiveCamera();
            _window.SetTargetGrid(null);
            _window.Title = Loc.GetString("obr-nadzor-window-title");
            RefreshStationList(state);
            return;
        }

        _window.Title = Loc.GetString("obr-nadzor-window-station", ("station", state.TargetStationName));
        _window.SessionStationLabel.Text = Loc.GetString("obr-nadzor-window-station", ("station", state.TargetStationName));

        var targetGrid = state.TargetGrid != null ? EntMan.GetEntity(state.TargetGrid) : (EntityUid?) null;
        if (targetGrid != null && EntMan.EntityExists(targetGrid.Value))
            _window.SetTargetGrid(targetGrid.Value);
        else
            _window.SetTargetGrid(null);

        UpdateCameraFeed(state);
        _window.UpdateCrewState(state.CrewSensors, state.HasCrewServer);
    }

    private void TryInitWindow()
    {
        if (_window != null)
            return;

        _window = this.CreateWindow<ObrNadzorWindow>();
        _window.Title = Loc.GetString("obr-nadzor-window-title");

        _window.TakeoverButton.OnPressed += _ => OpenConfirm();
        _window.ReleaseButton.OnPressed += _ => SendMessage(new ObrNadzorReleaseSessionBuiMsg());

        _window.CameraSelected += OnCameraSelected;
        _window.SubnetOpened += OnSubnetOpened;
        _window.CameraRefresh += OnRefresh;
        _window.SubnetRefresh += OnRefresh;
        _window.CameraSwitchTimer += OnCameraSwitchTimer;
        _window.CameraDisconnect += OnCameraDisconnect;
    }

    private void RefreshStationList(ObrNadzorBuiState state)
    {
        if (_window == null)
            return;

        _window.Stations.RemoveAllChildren();

        if (_selectedStationId != null && !state.Stations.ContainsKey(_selectedStationId.Value))
            _selectedStationId = null;

        if (_selectedStationId == null && state.Stations.Count == 1)
        {
            foreach (var key in state.Stations.Keys)
            {
                _selectedStationId = key;
                break;
            }
        }

        foreach (var (stationId, stationInfo) in state.Stations)
        {
            var stationButton = new ChoiceControl();
            stationButton.Set(stationInfo.Name, null);
            stationButton.Button.Pressed = _selectedStationId == stationId;
            stationButton.Button.OnPressed += _ =>
            {
                _selectedStationId = stationId;
                if (State is ObrNadzorBuiState current)
                    RefreshStationList(current);
            };
            _window.Stations.AddChild(stationButton);
        }

        _window.TakeoverButton.Disabled = _selectedStationId == null;
        _window.SetupStatus.Text = _selectedStationId != null && state.Stations.TryGetValue(_selectedStationId.Value, out var selected)
            ? Loc.GetString("obr-nadzor-status-station-selected", ("station", selected.Name))
            : Loc.GetString("obr-nadzor-status-idle");
    }

    private void UpdateCameraFeed(ObrNadzorBuiState state)
    {
        if (_window == null)
            return;

        var active = state.ActiveCamera != null ? EntMan.GetEntity(state.ActiveCamera) : (EntityUid?) null;
        if (active == null || !EntMan.EntityExists(active.Value))
        {
            ClearActiveCamera();
            _window.UpdateCameraState(null, state.Subnets, state.ActiveCameraAddress, state.ActiveSubnet, state.Cameras);
            return;
        }

        if (_currentCamera == null)
        {
            _eyeLerpingSystem.AddEye(active.Value);
            _currentCamera = active;
        }
        else if (_currentCamera != active)
        {
            _eyeLerpingSystem.RemoveEye(_currentCamera.Value);
            _eyeLerpingSystem.AddEye(active.Value);
            _currentCamera = active;
        }

        if (EntMan.TryGetComponent<EyeComponent>(active.Value, out var eye))
            _window.UpdateCameraState(eye.Eye, state.Subnets, state.ActiveCameraAddress, state.ActiveSubnet, state.Cameras);
        else
            _window.UpdateCameraState(null, state.Subnets, state.ActiveCameraAddress, state.ActiveSubnet, state.Cameras);
    }

    private void ClearActiveCamera()
    {
        if (_currentCamera == null)
            return;

        _cameraMonitorSystem.RemoveTimer(Owner);
        _eyeLerpingSystem.RemoveEye(_currentCamera.Value);
        _currentCamera = null;
    }

    private void OpenConfirm()
    {
        if (_selectedStationId is not { } stationId)
            return;

        _confirm?.Close();
        _confirm = new ObrNadzorConfirmWindow();
        _confirm.ConfirmText.SetMessage(Loc.GetString("obr-nadzor-confirm-text"));
        _confirm.CancelButton.OnPressed += _ => _confirm.Close();
        _confirm.ConfirmButton.OnPressed += _ =>
        {
            SendMessage(new ObrNadzorTakeoverBuiMsg(stationId));
            _confirm.Close();
        };
        _confirm.OpenCentered();
    }

    private void OnCameraSelected(string address, ProtoId<DeviceFrequencyPrototype>? subnet)
    {
        SendMessage(new ObrNadzorSwitchCameraBuiMsg(address, subnet));
    }

    private void OnSubnetOpened(ProtoId<DeviceFrequencyPrototype> subnet)
    {
        SendMessage(new ObrNadzorSelectSubnetBuiMsg(subnet));
    }

    private void OnCameraSwitchTimer()
    {
        if (_window != null)
            _cameraMonitorSystem.AddTimer(Owner, _window.OnSwitchTimerComplete);
    }

    private void OnRefresh()
    {
        SendMessage(new ObrNadzorRefreshBuiMsg());
    }

    private void OnCameraDisconnect()
    {
        SendMessage(new ObrNadzorDisconnectCameraBuiMsg());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
            return;

        ClearActiveCamera();
        _confirm?.Close();
        _window = null;
    }
}
