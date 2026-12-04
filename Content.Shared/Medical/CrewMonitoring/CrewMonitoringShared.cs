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

    // Fish-edit - параметр игнорирования неизвестных датчиков в конструкторе состояния UI
    public CrewMonitoringState(List<SuitSensorStatus> sensors, bool corpseAlertEnabled = false, bool ignoreUnknownSensorsEnabled = false)
    {
        Sensors = sensors;
        CorpseAlertEnabled = corpseAlertEnabled;
        IgnoreUnknownSensorsEnabled = ignoreUnknownSensorsEnabled; // Fish-edit - присваивание настройки игнорирования неизвестных датчиков
    }
}

[Serializable, NetSerializable]
public sealed class CrewMonitoringToggleCorpseAlertMessage : BoundUserInterfaceMessage
{
}
