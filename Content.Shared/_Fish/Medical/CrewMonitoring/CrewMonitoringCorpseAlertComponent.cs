#pragma warning disable IDE0130 // Файл физически в _Fish, но использует существующее пространство имён
using Robust.Shared.Serialization;

namespace Content.Shared.Medical.CrewMonitoring;

// Fish-edit - дополнение для игнорирования неизвестных датчиков
public sealed partial class CrewMonitoringCorpseAlertComponent
{
    /// <summary>
    ///     Whether unknown sensors should be ignored when forming the corpse alarm signal.
    ///     Unknown sensors remain visible in the monitor; only the alarm triggered by them is disabled.
    ///     Known sensors are processed as usual.
    /// </summary>
    [DataField]
    public bool IgnoreUnknownSensors = false;
}
