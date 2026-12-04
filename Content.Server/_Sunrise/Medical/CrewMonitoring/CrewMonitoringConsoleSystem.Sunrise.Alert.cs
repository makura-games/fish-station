using Content.Server.Power.EntitySystems;
using Content.Shared.Medical.CrewMonitoring;
using Content.Shared.Medical.SuitSensor; // Fish-edit - тип SuitSensorStatus для определения неизвестного датчика
using Content.Shared.Morgue.Components;
using Content.Shared.Power.Components;
using Content.Shared.PowerCell.Components;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

// ReSharper disable once CheckNamespace
namespace Content.Server.Medical.CrewMonitoring;

public sealed partial class CrewMonitoringConsoleSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private PowerReceiverSystem _powerReceiver = default!;

    private const float CriticalDamagePercentage = 1.0f;

    private void InitializeAlert()
    {
        SubscribeLocalEvent<CrewMonitoringConsoleComponent, MapInitEvent>(OnAlertMapInit);
        SubscribeLocalEvent<CrewMonitoringCorpseAlertComponent, CrewMonitoringToggleCorpseAlertMessage>(OnToggleCorpseAlert);
        SubscribeLocalEvent<CrewMonitoringCorpseAlertComponent, CrewMonitoringToggleIgnoreUnknownSensorsMessage>(OnToggleIgnoreUnknownSensors); // Fish-edit - игнорирование неизвестных датчиков
        SubscribeLocalEvent<CrewMonitoringCorpseAlertComponent, GetVerbsEvent<InteractionVerb>>(AddToggleVerb);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _gameTiming.CurTime;
        var query = EntityQueryEnumerator<CrewMonitoringConsoleComponent, CrewMonitoringCorpseAlertComponent>();
        while (query.MoveNext(out var uid, out var console, out var alert))
        {
            if (!alert.DoCorpseAlert || alert.NextCorpseAlertTime > curTime)
                continue;

            alert.NextCorpseAlertTime = curTime + TimeSpan.FromSeconds(alert.CorpseAlertTime);

            if (!HasCorpsesOutsideMorgue(console, alert)) // Fish-edit
                continue;

            TryPlayCorpseAlertSound(uid, alert);
        }
    }

    private void TryPlayCorpseAlertSound(EntityUid uid, CrewMonitoringCorpseAlertComponent alert)
    {
        if (HasComp<ActivatableUIRequiresPowerCellComponent>(uid) && TryComp<PowerCellDrawComponent>(uid, out _) && _cell.HasActivatableCharge(uid))
        {
            _audio.PlayPvs(alert.CorpseAlertSound, uid);
            return;
        }

        if (HasComp<ActivatableUIRequiresPowerComponent>(uid) && _powerReceiver.IsPowered(uid))
            _audio.PlayPvs(alert.CorpseAlertSound, uid);
    }

    private void OnAlertMapInit(EntityUid uid, CrewMonitoringConsoleComponent component, MapInitEvent args)
    {
        EnsureComp<CrewMonitoringCorpseAlertComponent>(uid);
    }

    private bool HasCorpsesOutsideMorgue(CrewMonitoringConsoleComponent component, CrewMonitoringCorpseAlertComponent alert) // Fish-edit
    {
        foreach (var sensor in component.ConnectedSensors.Values)
        {
            var damagePercentage = sensor.DamagePercentage;
            var isCritical = damagePercentage.HasValue && damagePercentage.Value >= CriticalDamagePercentage;

            if (sensor.IsAlive && !isCritical)
                continue;

            // Fish-start - при включённой настройке неизвестные датчики не вызывают тревогу о падших
            // Отфильтровываются только датчики с неизвестным владельцем; известные датчики обрабатываются как обычно.
            if (alert.IgnoreUnknownSensors && IsUnknownSensor(sensor))
                continue;
            // Fish-end

            if (!TryGetEntity(sensor.OwnerUid, out var ownerUid))
                continue;

            if (!IsEntityInMorgue(ownerUid.Value))
                return true;
        }

        return false;
    }

    // Fish-start - определение неизвестного датчика на основе существующей логики идентификации
    /// <summary>
    /// A sensor is considered unknown when its owner cannot be identified:
    /// no name, name matching the unknown-sensor marker, or an unresolvable owner entity.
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
    // Fish-end

    private bool IsEntityInMorgue(EntityUid entity)
    {
        var parent = Transform(entity).ParentUid;
        return HasComp<MorgueComponent>(parent);
    }

    private void OnToggleCorpseAlert(Entity<CrewMonitoringCorpseAlertComponent> ent, ref CrewMonitoringToggleCorpseAlertMessage args)
    {
        ToggleAlert(ent);
    }

    // Fish-start - переключение игнорирования неизвестных датчиков при формировании тревоги
    private void OnToggleIgnoreUnknownSensors(Entity<CrewMonitoringCorpseAlertComponent> ent, ref CrewMonitoringToggleIgnoreUnknownSensorsMessage args)
    {
        ToggleIgnoreUnknownSensors(ent);
    }

    public void ToggleIgnoreUnknownSensors(Entity<CrewMonitoringCorpseAlertComponent> ent)
    {
        ent.Comp.IgnoreUnknownSensors = !ent.Comp.IgnoreUnknownSensors;
        Dirty(ent.Owner, ent.Comp);
        UpdateUserInterface(ent.Owner);
    }
    // Fish-end

    private void AddToggleVerb(Entity<CrewMonitoringCorpseAlertComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!ent.Comp.ShowToggleVerb)
            return;

        if (!args.CanInteract || !args.CanAccess)
            return;

        var text = _loc.GetString(ent.Comp.DoCorpseAlert
            ? "item-toggle-deactivate-alert"
            : "item-toggle-activate-alert");

        args.Verbs.Add(new InteractionVerb
        {
            Text = text,
            Act = () => ToggleAlert(ent),
        });
    }

    public void ToggleAlert(Entity<CrewMonitoringCorpseAlertComponent> ent)
    {
        ent.Comp.DoCorpseAlert = !ent.Comp.DoCorpseAlert;
        Dirty(ent.Owner, ent.Comp);
        UpdateUserInterface(ent.Owner);
    }
}
