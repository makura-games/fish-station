using Content.Shared.Medical.SuitSensors;
using Robust.Shared.Serialization;

namespace Content.Shared.Medical.CrewMonitoring;

[Serializable, NetSerializable]
public enum CrewMonitoringUIKey
{
    Key
}

[Serializable, NetSerializable]
public sealed class CrewMonitoringState : BoundUserInterfaceState
{
    public List<SuitSensorStatus> Sensors;
    public bool CorpseAlertEnabled;

    // Fish-edit - игнорирование неизвестных датчиков при формировании тревоги
    public bool IgnoreUnknownSensorsEnabled;

    public CrewMonitoringState(List<SuitSensorStatus> sensors, bool corpseAlertEnabled = false, bool ignoreUnknownSensorsEnabled = false)
    {
        Sensors = sensors;
        CorpseAlertEnabled = corpseAlertEnabled;
        IgnoreUnknownSensorsEnabled = ignoreUnknownSensorsEnabled;
    }
}

[Serializable, NetSerializable]
public sealed class CrewMonitoringToggleCorpseAlertMessage : BoundUserInterfaceMessage
{
}

// Fish-edit - переключение игнорирования неизвестных датчиков при формировании тревоги
[Serializable, NetSerializable]
public sealed class CrewMonitoringToggleIgnoreUnknownSensorsMessage : BoundUserInterfaceMessage
{
}
