using System.Numerics;
using Content.Client._Starlight;
using Content.Client.Eye;
using Content.Client.SurveillanceCamera;
using Content.Shared._Fish.ObrNadzor;
using Content.Shared.DeviceNetwork;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._Fish.ObrNadzor;

[UsedImplicitly]
public sealed class ObrNadzorBoundUserInterface : BoundUserInterface
{
    private readonly ObrNadzorCameraEyeSystem _cameraEyeSystem;
    private readonly SurveillanceCameraMonitorSystem _cameraMonitorSystem;

    private ObrNadzorWindow? _window;
    private DefaultWindow? _confirm;
    private int? _selectedStationId;
    private EntityUid? _currentCamera;

    public ObrNadzorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _cameraEyeSystem = EntMan.System<ObrNadzorCameraEyeSystem>();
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
            _cameraEyeSystem.AcquireCameraEye(Owner, active.Value);
            _currentCamera = active;
        }
        else if (_currentCamera != active)
        {
            _cameraEyeSystem.ReleaseCameraEye(Owner, _currentCamera.Value);
            _cameraEyeSystem.AcquireCameraEye(Owner, active.Value);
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
        _cameraEyeSystem.ReleaseCameraEye(Owner, _currentCamera.Value);
        _currentCamera = null;
    }

    private void OpenConfirm()
    {
        if (_selectedStationId is not { } stationId)
            return;

        _confirm?.Close();

        var confirmText = new RichTextLabel
        {
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        confirmText.SetMessage(Loc.GetString("obr-nadzor-confirm-text"));

        var cancelButton = new Button
        {
            Text = Loc.GetString("obr-nadzor-confirm-cancel"),
            HorizontalExpand = true,
            StyleClasses = { "OpenRight" },
        };

        var confirmButton = new Button
        {
            Text = Loc.GetString("obr-nadzor-confirm-ok"),
            HorizontalExpand = true,
            StyleClasses = { "Caution", "OpenLeft" },
        };

        var confirm = new DefaultWindow
        {
            Title = Loc.GetString("obr-nadzor-confirm-title"),
            MinSize = new Vector2(400, 180),
            SetWidth = 460,
            MaxWidth = 520,
        };

        confirm.Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(12),
            Children =
            {
                confirmText,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    HorizontalExpand = true,
                    Margin = new Thickness(0, 16, 0, 0),
                    Children = { cancelButton, confirmButton },
                },
            },
        });

        cancelButton.OnPressed += _ => confirm.Close();
        confirmButton.OnPressed += _ =>
        {
            SendMessage(new ObrNadzorTakeoverBuiMsg(stationId));
            confirm.Close();
        };

        _confirm = confirm;
        confirm.OpenCentered();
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

/// <summary>
/// Учёт открытых окон консоли надзора для одной камеры, чтобы закрытие одного окна
/// не снимало клиентскую интерполяцию глаза, пока камеру показывает другое окно.
/// </summary>
public sealed partial class ObrNadzorCameraEyeSystem : EntitySystem
{
    [Dependency] private EyeLerpingSystem _eyeLerping = default!;

    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _cameraLeases = new();

    public override void Shutdown()
    {
        base.Shutdown();
        _cameraLeases.Clear();
    }

    public void AcquireCameraEye(EntityUid consoleOwner, EntityUid camera)
    {
        if (!Exists(camera))
            return;

        if (!_cameraLeases.TryGetValue(camera, out var owners))
        {
            owners = new HashSet<EntityUid>();
            _cameraLeases[camera] = owners;
        }
        else
        {
            owners.RemoveWhere(id => !Exists(id) || Terminating(id));
        }

        var hadOwners = owners.Count > 0;
        owners.Add(consoleOwner);

        if (!hadOwners || !HasComp<LerpingEyeComponent>(camera))
            _eyeLerping.AddEye(camera);
    }

    public void ReleaseCameraEye(EntityUid consoleOwner, EntityUid camera)
    {
        if (!_cameraLeases.TryGetValue(camera, out var owners))
            return;

        owners.Remove(consoleOwner);
        owners.RemoveWhere(id => !Exists(id) || Terminating(id));

        if (owners.Count > 0)
            return;

        _cameraLeases.Remove(camera);

        if (Exists(camera))
            _eyeLerping.RemoveEye(camera);
    }
}
