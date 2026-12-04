using Content.Shared.Medical.CrewMonitoring;
using Content.Shared.Medical.SuitSensors;

#pragma warning disable IDE0130 // Файл физически в _Fish, но использует существующее пространство имён
namespace Content.Server.Medical.CrewMonitoring;

// Fish-start - дополнение: игнорирование неизвестных датчиков при формировании тревоги
public sealed partial class CrewMonitoringConsoleSystem
{
    private void InitializeIgnoreUnknownSensors()
    {
        SubscribeLocalEvent<CrewMonitoringCorpseAlertComponent, CrewMonitoringToggleIgnoreUnknownSensorsMessage>(OnToggleIgnoreUnknownSensors);
    }

    private void OnToggleIgnoreUnknownSensors(Entity<CrewMonitoringCorpseAlertComponent> ent, ref CrewMonitoringToggleIgnoreUnknownSensorsMessage args)
    {
        // Принимается явное состояние, а не инверсия: повторные и одновременные запросы не теряют выбор пользователя.
        SetIgnoreUnknownSensors(ent, args.Ignored);
    }

    /// <summary>
    /// Sets the "ignore unknown sensors" setting on this console to the given value.
    /// </summary>
    public void SetIgnoreUnknownSensors(Entity<CrewMonitoringCorpseAlertComponent> ent, bool ignored)
    {
        ent.Comp.IgnoreUnknownSensors = ignored;
        Dirty(ent.Owner, ent.Comp);
        UpdateUserInterface(ent.Owner);
    }

    /// <summary>
    /// A sensor is considered unknown when its owner cannot be identified:
    /// no name, name matching the unknown-sensor marker, or an unresolvable owner entity.
    /// Unknown sensors remain visible in the monitor; only the alarm triggered by them is disabled.
    /// </summary>
    private bool IsUnknownSensor(SuitSensorStatus sensor)
    {
        if (string.IsNullOrWhiteSpace(sensor.Name))
            return true;

        if (sensor.Name == _loc.GetString("suit-sensor-component-unknown-name"))
            return true;

        if (!TryGetEntity(sensor.OwnerUid, out _))
            return true;

        return false;
    }

    /// <summary>
    /// Determines whether a sensor should be skipped during the corpse alarm check
    /// due to the "ignore unknown sensors" setting on this console's alert component.
    /// </summary>
    private bool ShouldSkipUnknownSensorForAlert(SuitSensorStatus sensor, CrewMonitoringCorpseAlertComponent alert)
    {
        return alert.IgnoreUnknownSensors && IsUnknownSensor(sensor);
    }
}
// Fish-end
