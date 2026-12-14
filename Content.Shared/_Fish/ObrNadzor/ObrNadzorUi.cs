using Content.Shared.Actions;
using Content.Shared.DeviceNetwork;
using Content.Shared.Medical.SuitSensors;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Fish.ObrNadzor;

[Serializable, NetSerializable]
public enum ObrNadzorUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class ObrNadzorBuiState : BoundUserInterfaceState
{
    public required Dictionary<int, ObrNadzorStationEntry> Stations { get; init; }

    public bool SessionActive { get; init; }

    public int? TargetStationId { get; init; }

    public string TargetStationName { get; init; } = string.Empty;

    public NetEntity? TargetGrid { get; init; }

    public NetEntity? ActiveCamera { get; init; }

    public string ActiveCameraAddress { get; init; } = string.Empty;

    public ProtoId<DeviceFrequencyPrototype>? ActiveSubnet { get; init; }

    public HashSet<ProtoId<DeviceFrequencyPrototype>> Subnets { get; init; } = new();

    public Dictionary<string, string> Cameras { get; init; } = new();

    public List<SuitSensorStatus> CrewSensors { get; init; } = new();

    public bool HasCrewServer { get; init; }
}

[Serializable, NetSerializable]
public sealed class ObrNadzorStationEntry
{
    public required int StationId { get; init; }
    public required string Name { get; init; }
}

[Serializable, NetSerializable]
public sealed class ObrNadzorTakeoverBuiMsg(int stationId) : BoundUserInterfaceMessage
{
    public int StationId { get; } = stationId;
}

[Serializable, NetSerializable]
public sealed class ObrNadzorReleaseSessionBuiMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class ObrNadzorSwitchCameraBuiMsg(string address, ProtoId<DeviceFrequencyPrototype>? subnet = null) : BoundUserInterfaceMessage
{
    public string Address { get; } = address;
    public ProtoId<DeviceFrequencyPrototype>? Subnet { get; } = subnet;
}

[Serializable, NetSerializable]
public sealed class ObrNadzorSelectSubnetBuiMsg(ProtoId<DeviceFrequencyPrototype> subnet) : BoundUserInterfaceMessage
{
    public ProtoId<DeviceFrequencyPrototype> Subnet { get; } = subnet;
}

[Serializable, NetSerializable]
public sealed class ObrNadzorDisconnectCameraBuiMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class ObrNadzorRefreshBuiMsg : BoundUserInterfaceMessage;

public sealed partial class ObrNadzorReleaseSessionEvent : InstantActionEvent;
