using Robust.Shared.Serialization;

#pragma warning disable IDE0130 // Файл физически в _Fish, но использует существующее пространство имён
namespace Content.Shared.Medical.CrewMonitoring;

// Fish-edit - переключение игнорирования неизвестных датчиков при формировании тревоги; передаётся явное состояние, а не инверсия
[Serializable, NetSerializable]
public sealed class CrewMonitoringToggleIgnoreUnknownSensorsMessage(bool ignored) : BoundUserInterfaceMessage
{
    /// <summary>
    ///     Requested state of the setting: true - ignore unknown sensors in the alarm check, false - process them as usual.
    /// </summary>
    public bool Ignored { get; } = ignored;
}
