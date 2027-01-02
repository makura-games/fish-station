using Content.Shared._Fish.Ipc;
using Content.Shared._Fish.Netrunner;
using Content.Shared._Sunrise.Biocode;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Managers;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Emp;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Examine;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Mindshield.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Overlays;
using Content.Shared.Radio.Components;
using Content.Shared.Stunnable;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.SurveillanceCamera.Components;
using Content.Server.Construction.Components;
using Content.Server.Mech.Systems;
using Content.Server.Medical.CrewMonitoring;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Power.SMES;
using Content.Server.SurveillanceCamera;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Mech.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.PowerCell;
using Content.Shared.Tag;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Content.Shared.UserInterface;
using Content.Shared.Vehicle.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Fish.Netrunner;

/// <summary>Device-specific adapters; program transactions remain in NetrunnerSystem.</summary>
public sealed partial class NetrunnerEffectsSystem : EntitySystem
{
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private SharedPoweredLightSystem _light = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SurveillanceCameraSystem _camera = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private NetrunnerDisruptionSystem _disruption = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedTemperatureSystem _temperature = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private CrewMonitoringServerSystem _crewMonitoring = default!;
    private static readonly ProtoId<TagPrototype> AccessBreakerImmuneTag = "AccessBreakerImmune";
    private static readonly EntProtoId PortBreachSparksEffect = "EffectSparks";
    private static readonly SoundSpecifier PortBreachSparksSound = new SoundCollectionSpecifier("sparks");

    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private ApcSystem _apc = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private ActivatableUISystem _activatableUi = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private ISharedAdminManager _adminManager = default!;
    [Dependency] private BiocodeSystem _biocode = default!;
    [Dependency] private MechSystem _mech = default!;
    [Dependency] private VehicleSystem _vehicle = default!;
    [Dependency] private EntityQuery<AccessReaderComponent> _accessReaderQuery = default!;
    [Dependency] private EntityQuery<BiocodeComponent> _biocodeQuery = default!;
    [Dependency] private EntityQuery<NetrunnerPortBreachComponent> _portBreachQuery = default!;
    [Dependency] private EntityQuery<ApcComponent> _apcQuery = default!;
    [Dependency] private EntityQuery<ApcPowerReceiverComponent> _powerReceiverQuery = default!;
    [Dependency] private EntityQuery<PowerNetworkBatteryComponent> _netBatteryQuery = default!;
    [Dependency] private EntityQuery<BatteryDischargerComponent> _dischargerQuery = default!;
    [Dependency] private EntityQuery<PowerSupplierComponent> _powerSupplierQuery = default!;
    [Dependency] private EntityQuery<SmesComponent> _smesQuery = default!;
    [Dependency] private EntityQuery<ComputerComponent> _computerQuery = default!;
    [Dependency] private EntityQuery<ActivatableUIComponent> _activatableUiQuery = default!;
    [Dependency] private EntityQuery<NetrunnerUserComponent> _userQuery = default!;
    [Dependency] private EntityQuery<NetrunnerDisruptionComponent> _disruptionQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<FishIpcComponent> _ipcQuery = default!;
    [Dependency] private EntityQuery<MechComponent> _mechQuery = default!;
    [Dependency] private EntityQuery<BlindableComponent> _blindableQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<GunComponent> _gunQuery = default!;
    [Dependency] private EntityQuery<BatteryAmmoProviderComponent> _batteryAmmoQuery = default!;
    [Dependency] private EntityQuery<StaminaComponent> _staminaQuery = default!;
    [Dependency] private EntityQuery<TemperatureComponent> _temperatureQuery = default!;
    [Dependency] private EntityQuery<ImplantedComponent> _implantedQuery = default!;
    [Dependency] private EntityQuery<MindShieldImplantComponent> _mindShieldQuery = default!;
    [Dependency] private EntityQuery<SubdermalImplantComponent> _subdermalQuery = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<LightBulbComponent> _lightBulbQuery = default!;
    [Dependency] private EntityQuery<HeadsetComponent> _headsetQuery = default!;
    [Dependency] private EntityQuery<SuitSensorComponent> _suitSensorQuery = default!;
    [Dependency] private EntityQuery<EmpDisabledComponent> _empDisabledQuery = default!;
    [Dependency] private EntityQuery<EmagSiliconLawComponent> _emagLawQuery = default!;
    [Dependency] private EntityQuery<DeviceNetworkComponent> _deviceNetQuery = default!;
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AirlockComponent, NetrunnerValidateHackEvent>(OnValidateAirlock);
        SubscribeLocalEvent<AirlockComponent, NetrunnerApplyHackEvent>(OnApplyAirlock);
        SubscribeLocalEvent<SurveillanceCameraComponent, NetrunnerValidateHackEvent>(OnValidateCamera);
        SubscribeLocalEvent<SurveillanceCameraComponent, NetrunnerApplyHackEvent>(OnApplyCamera);
        SubscribeLocalEvent<PoweredLightComponent, NetrunnerValidateHackEvent>(OnValidateLight);
        SubscribeLocalEvent<PoweredLightComponent, NetrunnerApplyHackEvent>(OnApplyLight);
        SubscribeLocalEvent<MobStateComponent, NetrunnerValidateHackEvent>(OnValidatePerson);
        SubscribeLocalEvent<MobStateComponent, NetrunnerApplyHackEvent>(OnApplyPerson);
        SubscribeLocalEvent<GunComponent, NetrunnerValidateHackEvent>(OnValidateWeapon);
        SubscribeLocalEvent<GunComponent, NetrunnerApplyHackEvent>(OnApplyWeapon);
        SubscribeLocalEvent<ComputerComponent, NetrunnerValidateHackEvent>(OnValidateComputer);
        SubscribeLocalEvent<ComputerComponent, NetrunnerApplyHackEvent>(OnApplyComputer);
        SubscribeLocalEvent<ApcPowerReceiverComponent, NetrunnerValidateHackEvent>(OnValidatePowerReceiver);
        SubscribeLocalEvent<ApcPowerReceiverComponent, NetrunnerApplyHackEvent>(OnApplyPowerReceiver);
        SubscribeLocalEvent<PowerNetworkBatteryComponent, NetrunnerValidateHackEvent>(OnValidatePowerNode);
        SubscribeLocalEvent<PowerNetworkBatteryComponent, NetrunnerApplyHackEvent>(OnApplyPowerNode);
        SubscribeLocalEvent<NetrunnerDisruptionComponent, SurveillanceCameraSetActiveAttemptEvent>(OnCameraActivate);
        SubscribeLocalEvent<NetrunnerDisruptionComponent, ApcToggleMainBreakerAttemptEvent>(OnApcToggleAttempt);
        SubscribeLocalEvent<NetrunnerDisruptionComponent, NetrunnerDisruptionEndedEvent>(OnDisruptionRemoved);
        SubscribeLocalEvent<NetrunnerPortBreachComponent, GotEmaggedEvent>(OnPortBreachRealEmag);
        SubscribeLocalEvent<NetrunnerPortBreachComponent, OnAccessOverriderAccessUpdatedEvent>(OnPortBreachAccessModified);
        SubscribeLocalEvent<NetrunnerPortBreachComponent, AccessReaderConfigurationChangedEvent>(OnPortBreachAccessModified);
        SubscribeLocalEvent<NetrunnerAuditComponent, NetrunnerForensicScanEvent>(OnForensicScanAudit);
        SubscribeLocalEvent<NetrunnerAuditComponent, NetrunnerValidateHackEvent>(OnValidateAudit);
        SubscribeLocalEvent<NetrunnerAuditComponent, NetrunnerApplyHackEvent>(OnApplyAudit);
    }

    private void OnValidateAirlock(Entity<AirlockComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (args.Ability.Kind == NetrunnerHackKind.LockAirlock)
        {
            args.Supported = true;
            args.Device = ent;
            args.Allowed = ent.Comp.Powered && !_door.IsBolted(ent)
                && _doorQuery.TryComp(ent, out var closedDoor) && closedDoor.State == DoorState.Closed
                && !_disruptionQuery.HasComp(ent);
            return;
        }
        if (args.Ability.Kind != NetrunnerHackKind.OpenAirlock)
            return;
        args.Supported = true;
        args.Device = ent;
        args.Allowed = ent.Comp.Powered && !_door.IsBolted(ent)
            && _doorQuery.TryComp(ent, out var door) && door.State is DoorState.Closed or DoorState.Denying
            && _door.CanOpen(ent, user: null);
    }

    private void OnApplyAirlock(Entity<AirlockComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        if (args.Ability.Kind == NetrunnerHackKind.OpenAirlock)
            args.Applied = _door.TryOpen(ent, user: null);
        else if (args.Ability.Kind == NetrunnerHackKind.LockAirlock)
        {
            Suppress(ent, args.Ability);
            args.Applied = true;
        }
    }

    private void OnValidateCamera(Entity<SurveillanceCameraComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (args.Ability.Kind != NetrunnerHackKind.DisableCamera)
            return;
        args.Supported = true;
        args.Device = ent;
        args.Allowed = ent.Comp.Active && _power.IsPowered((ent.Owner, null))
            && !_disruptionQuery.HasComp(ent);
    }

    private void OnApplyCamera(Entity<SurveillanceCameraComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        if (args.Ability.Kind != NetrunnerHackKind.DisableCamera)
            return;
        Suppress(ent, args.Ability);
        _camera.SetActive(ent, false);
        args.Applied = true;
    }

    private bool CanDisableLight(Entity<PoweredLightComponent> ent)
    {
        return ent.Comp.On
            && _light.GetBulb(ent) is { } bulb
            && _lightBulbQuery.TryComp(bulb, out var lightBulb)
            && lightBulb.State == LightBulbState.Normal
            && _power.IsPowered((ent.Owner, null))
            && !_disruptionQuery.HasComp(ent);
    }

    private void OnValidateLight(Entity<PoweredLightComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (args.Ability.Kind != NetrunnerHackKind.DisableLight)
            return;
        args.Supported = true;
        args.Device = ent;
        args.Allowed = CanDisableLight(ent);
    }

    private void OnApplyLight(Entity<PoweredLightComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        if (args.Ability.Kind != NetrunnerHackKind.DisableLight || !CanDisableLight(ent))
            return;
        Suppress(ent, args.Ability);
        _light.RefreshLight(ent);
        args.Applied = true;
    }

    private void OnValidatePerson(Entity<MobStateComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (ent.Comp.CurrentState != MobState.Alive)
            return;
        if (args.Ability.Kind is NetrunnerHackKind.ShortCircuit or NetrunnerHackKind.MotorInterference
            or NetrunnerHackKind.OpticalGlitch or NetrunnerHackKind.LockWeapon or NetrunnerHackKind.GripShock
            or NetrunnerHackKind.NeuralStatic or NetrunnerHackKind.ThermalSurge or NetrunnerHackKind.BatteryDrain)
        {
            args.Supported = true;
            args.Allowed = CanAffectCombatTarget(ent, args.Ability.Kind, out var device, out var researchTarget);
            args.Device = device;
            args.ResearchTarget = researchTarget;
            return;
        }
        if (args.Ability.Kind == NetrunnerHackKind.PortBreach)
        {
            args.Supported = true;
            args.Device = ent;
            args.ResearchTarget = ent;
            // Fish-edit: Среди мобов «Портовый взлом» работает только на носителях настоящего импланта защиты разума.
            args.Allowed = HasMindshieldImplant(ent);
            return;
        }
        if (args.Ability.Kind == NetrunnerHackKind.NeuralOverload)
        {
            args.Supported = true;
            args.Device = ent;
            args.Allowed = HasMindshieldImplant(ent);
            return;
        }
        if (args.Ability.Kind == NetrunnerHackKind.DisableHeadset)
        {
            args.Supported = true;
            if (_inventory.TryGetSlotEntity(ent, "ears", out var headset)
                && _headsetQuery.TryComp(headset, out var component))
            {
                args.Device = headset;
                args.Allowed = component.IsEquipped && component.Enabled
                    && !_disruptionQuery.HasComp(headset);
            }
            return;
        }
        if (args.Ability.Kind != NetrunnerHackKind.DisableSensors)
            return;
        args.Supported = true;
        var slots = _inventory.GetSlotEnumerator((ent.Owner, null), SlotFlags.All);
        while (slots.NextItem(out var item, out _))
        {
            if (!_suitSensorQuery.TryComp(item, out var sensor) || sensor.User != ent.Owner
                || sensor.Mode == SuitSensorMode.SensorOff || _disruptionQuery.HasComp(item))
                continue;
            args.Device = item;
            args.Allowed = true;
            return;
        }
    }

    private void OnApplyPerson(Entity<MobStateComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        switch (args.Ability.Kind)
        {
            case NetrunnerHackKind.GripShock:
            case NetrunnerHackKind.NeuralStatic:
            case NetrunnerHackKind.ThermalSurge:
            case NetrunnerHackKind.BatteryDrain:
                args.Applied = TryApplyExpandedProgram(ent, args.Device, args.User, args.Ability);
                break;
            case NetrunnerHackKind.ShortCircuit:
            case NetrunnerHackKind.MotorInterference:
            case NetrunnerHackKind.OpticalGlitch:
            case NetrunnerHackKind.LockWeapon:
                if (!CanAffectCombatTarget(ent, args.Ability.Kind, out var device) || device != args.Device)
                    break;
                if (args.Ability.Kind == NetrunnerHackKind.ShortCircuit)
                {
                    var damaged = _damageable.TryChangeDamage((ent.Owner, null), args.Ability.Damage, origin: args.User);
                    if (IsMechTarget(ent))
                    {
                        // Fish-edit: Короткое замыкание на мехе наносит электроурон и временно обездвиживает шасси на 5 секунд.
                        var immobilized = false;
                        if (!_disruptionQuery.HasComp(ent))
                        {
                            Suppress(ent, args.Ability, ent, TimeSpan.FromSeconds(5));
                            immobilized = true;
                        }
                        args.Applied = damaged || immobilized;
                    }
                    else
                    {
                        // Fish-edit: Короткое замыкание опрокидывает борга/КПБ аналогично ЭМАГ/ФриМАГ.
                        var stunTime = _emagLawQuery.TryComp(ent, out var emagLaw) && emagLaw.StunTime > TimeSpan.Zero
                            ? emagLaw.StunTime
                            : TimeSpan.FromSeconds(5);
                        var stunned = _stun.TryUpdateParalyzeDuration(ent, stunTime);
                        args.Applied = damaged || stunned;
                    }
                }
                else if (args.Ability.Kind == NetrunnerHackKind.OpticalGlitch
                    && IsOpticalGlitchWithoutBlindable(ent))
                {
                    // Fish-edit: Борги без BlindableComponent и мехи получают оптический сбой через NetrunnerDisruptionComponent и клиентский оверлей.
                    Suppress(args.Device, args.Ability, ent);
                    args.Applied = true;
                }
                else
                {
                    Suppress(args.Device, args.Ability, ent);
                    args.Applied = true;
                }
                if (args.Applied)
                {
                    var recipient = _mechQuery.HasComp(ent) ? _vehicle.GetOperatorOrNull(ent.Owner) : ent.Owner;
                    if (recipient is { } notifyTarget)
                        _popup.PopupEntity(Loc.GetString("fish-netrunner-combat-warning"), ent, notifyTarget);
                }
                break;
            case NetrunnerHackKind.PortBreach:
                if (!HasMindshieldImplant(ent))
                    break;
                // Fish-edit: Для киборгов и КПБ с ЗР при наличии ограниченного доступа также снимаем его с эффектом дешифратора.
                if (IsSyntheticTarget(ent))
                    TryApplyPortBreachAccess(ent.Owner, args.User, args.Ability);
                args.Applied = true;
                break;
            case NetrunnerHackKind.NeuralOverload:
                args.Applied = HasMindshieldImplant(ent)
                    && _stun.TryUpdateParalyzeDuration(ent, args.Ability.Duration);
                break;
            case NetrunnerHackKind.DisableHeadset:
            case NetrunnerHackKind.DisableSensors:
                Suppress(args.Device, args.Ability);
                if (args.Ability.Kind == NetrunnerHackKind.DisableSensors
                    && _deviceNetQuery.TryComp(args.Device, out var sensorNet)
                    && !string.IsNullOrEmpty(sensorNet.Address))
                {
                    _crewMonitoring.RemoveSensorStatus(sensorNet.Address);
                }
                _popup.PopupEntity(Loc.GetString(args.Ability.Kind == NetrunnerHackKind.DisableHeadset
                    ? "fish-netrunner-headset-warning" : "fish-netrunner-sensors-warning"), ent, ent);
                args.Applied = true;
                break;
        }
    }

    private void OnValidateWeapon(Entity<GunComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (args.Ability.Kind == NetrunnerHackKind.BatteryDrain)
        {
            args.Supported = true;
            args.Allowed = TryGetDrainBattery(ent, out var device, out var researchTarget);
            args.Device = device;
            args.ResearchTarget = researchTarget;
            return;
        }
        if (args.Ability.Kind != NetrunnerHackKind.LockWeapon)
            return;
        args.Supported = true;
        args.Device = ent;
        args.Allowed = CanLockWeapon(ent);
    }

    private void OnApplyWeapon(Entity<GunComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        if (args.Ability.Kind == NetrunnerHackKind.BatteryDrain)
        {
            args.Applied = TryDrainBattery(ent, args.Device, args.Ability.ChargeFraction);
            return;
        }
        if (args.Ability.Kind != NetrunnerHackKind.LockWeapon || !CanLockWeapon(ent))
            return;
        Suppress(ent, args.Ability);
        args.Applied = true;
    }

    private bool CanLockWeapon(EntityUid weapon)
        => _gunQuery.HasComp(weapon) && _batteryAmmoQuery.HasComp(weapon)
            && !_disruptionQuery.HasComp(weapon);

    private bool IsSyntheticTarget(EntityUid target)
        => _borgQuery.HasComp(target) || _ipcQuery.HasComp(target);

    private bool IsMechTarget(EntityUid target)
        => _mechQuery.TryComp(target, out var mech) && !mech.Broken;

    private bool IsOpticalGlitchWithoutBlindable(EntityUid target)
        => (_borgQuery.HasComp(target) || IsMechTarget(target)) && !_blindableQuery.HasComp(target);

    private bool CanAffectCombatTarget(EntityUid target, NetrunnerHackKind kind, out EntityUid device)
        => CanAffectCombatTarget(target, kind, out device, out _);

    private bool CanAffectCombatTarget(EntityUid target, NetrunnerHackKind kind, out EntityUid device, out EntityUid? researchTarget)
    {
        device = target;
        researchTarget = null;
        if (!_mobStateQuery.TryComp(target, out var mob) || mob.CurrentState != MobState.Alive)
            return false;
        switch (kind)
        {
            case NetrunnerHackKind.ShortCircuit:
                return (IsSyntheticTarget(target) || IsMechTarget(target)) && _damageableQuery.HasComp(target);
            case NetrunnerHackKind.MotorInterference:
                return (IsSyntheticTarget(target) || IsMechTarget(target) || HasMindshieldImplant(target))
                    && !_disruptionQuery.HasComp(target);
            case NetrunnerHackKind.OpticalGlitch:
                if (IsOpticalGlitchWithoutBlindable(target))
                    return !_disruptionQuery.HasComp(target);
                if (!_blindableQuery.HasComp(target))
                    return false;
                if (IsSyntheticTarget(target))
                    return !_disruptionQuery.HasComp(target);
                if (!_inventory.TryGetSlotEntity(target, "eyes", out var glasses)
                    || !(HasComp<ShowHealthBarsComponent>(glasses) || HasComp<ShowHealthIconsComponent>(glasses)
                        || HasComp<ShowJobIconsComponent>(glasses) || HasComp<ShowCriminalRecordIconsComponent>(glasses)
                        || HasComp<ShowMindShieldIconsComponent>(glasses)
                        || HasComp<ShowNetrunnerMindShieldIconsComponent>(glasses)))
                    return false;
                device = glasses.Value;
                return !_disruptionQuery.HasComp(device);
            case NetrunnerHackKind.LockWeapon:
                if (_mechQuery.TryComp(target, out var mech) && !mech.Broken)
                {
                    if (mech.CurrentSelectedEquipment is not { } equip || !CanLockWeapon(equip))
                        return false;
                    device = equip;
                    return true;
                }
                if (!_hands.TryGetActiveItem((target, null), out var gun) || !CanLockWeapon(gun.Value))
                    return false;
                device = gun.Value;
                return true;
            case NetrunnerHackKind.GripShock:
                return (IsSyntheticTarget(target) || HasMindshieldImplant(target))
                    && _hands.TryGetActiveItem((target, null), out _);
            case NetrunnerHackKind.NeuralStatic:
                return (IsSyntheticTarget(target) || HasMindshieldImplant(target))
                    && _staminaQuery.TryComp(target, out var stamina)
                    && !stamina.Critical;
            case NetrunnerHackKind.ThermalSurge:
                if (!IsSyntheticTarget(target) && !IsMechTarget(target) && !HasMindshieldImplant(target))
                    return false;
                if (_temperatureQuery.TryComp(target, out var temperature) && temperature.HeatCapacity > 0)
                    return true;
                return (_borgQuery.HasComp(target) || IsMechTarget(target)) && _damageableQuery.HasComp(target);
            case NetrunnerHackKind.BatteryDrain:
                if (!TryGetDrainBattery(target, out device, out var drainTarget))
                    return false;
                researchTarget = drainTarget;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Returns true if the target currently has a genuine mindshield implant installed.</summary>
    public bool HasMindshieldImplant(EntityUid target)
    {
        if (!_implantedQuery.TryComp(target, out var implanted))
            return false;
        foreach (var implant in implanted.ImplantContainer.ContainedEntities)
        {
            if (_mindShieldQuery.HasComp(implant)
                && _subdermalQuery.TryComp(implant, out var subdermal)
                && subdermal.ImplantedEntity == target)
                return true;
        }
        return false;
    }

    private void Suppress(EntityUid device, NetrunnerAbilityPrototype ability, EntityUid? affectedUser = null, TimeSpan? durationOverride = null)
    {
        var component = EnsureComp<NetrunnerDisruptionComponent>(device);
        component.Kind = ability.Kind;
        component.EndsAt = _timing.CurTime + (durationOverride ?? ability.Duration);
        component.AffectedUser = affectedUser;
        component.MovementMultiplier = ability.MovementMultiplier;
        Dirty(device, component);
        _disruption.RefreshEffect((device, component));
    }

    private void OnCameraActivate(Entity<NetrunnerDisruptionComponent> ent, ref SurveillanceCameraSetActiveAttemptEvent args)
    {
        if (ent.Comp.LifeStage < ComponentLifeStage.Stopping && ent.Comp.Kind == NetrunnerHackKind.DisableCamera)
            args.Cancelled = true;
    }

    private void OnApcToggleAttempt(Entity<NetrunnerDisruptionComponent> ent, ref ApcToggleMainBreakerAttemptEvent args)
    {
        if (ent.Comp.LifeStage < ComponentLifeStage.Stopping
            && ent.Comp.Kind is NetrunnerHackKind.PowerCut or NetrunnerHackKind.GridOverload)
            args.Cancelled = true;
    }

    private void OnDisruptionRemoved(Entity<NetrunnerDisruptionComponent> ent, ref NetrunnerDisruptionEndedEvent args)
    {
        if (Terminating(ent))
            return;
        if (ent.Comp.Kind == NetrunnerHackKind.DisableLight)
            _light.RefreshLight(ent);
        else if (ent.Comp.Kind == NetrunnerHackKind.DisableCamera
            && !_empDisabledQuery.HasComp(ent) && _power.IsPowered((ent.Owner, null)))
            _camera.SetActive(ent, true);
        else if (ent.Comp.Kind == NetrunnerHackKind.PowerCut)
        {
            if (_apcQuery.TryComp(ent, out var apc) && _netBatteryQuery.TryComp(ent, out var apcBat))
            {
                if (!apc.MainBreakerEnabled && !_empDisabledQuery.HasComp(ent))
                    _apc.ApcToggleBreaker(ent.Owner, apc, apcBat);
            }
            else if (_netBatteryQuery.TryComp(ent, out var subBat) && !_smesQuery.HasComp(ent))
            {
                subBat.CanDischarge = true;
            }
            else if (_powerReceiverQuery.TryComp(ent, out var receiver) && receiver.PowerDisabled)
            {
                _power.SetPowerDisabled(ent.Owner, false, receiver);
            }
        }
        else if (ent.Comp.Kind == NetrunnerHackKind.PortBreach)
        {
            RestorePortBreachAccess(ent.Owner);
        }
    }

    private void OnPortBreachRealEmag(Entity<NetrunnerPortBreachComponent> ent, ref GotEmaggedEvent args)
    {
        // Fish-edit: Настоящий AccessBreaker навсегда снимает доступ и отменяет автовозврат от «Портового взлома».
        if (args.EmagUid == null || !_emag.CompareFlag(args.Type, EmagType.Access))
            return;

        args.Handled = true;
        args.Repeatable = true;
        CancelPortBreachRestore(ent.Owner);
    }

    private void OnPortBreachAccessModified<TEvent>(Entity<NetrunnerPortBreachComponent> ent, ref TEvent args)
    {
        // Fish-edit: Ручное изменение доступа (например, через AccessConfigurator) отменяет автовозврат.
        CancelPortBreachRestore(ent.Owner);
    }

    private void CancelPortBreachRestore(EntityUid uid)
    {
        RemComp<NetrunnerPortBreachComponent>(uid);
        if (_disruptionQuery.TryComp(uid, out var disruption)
            && disruption.Kind == NetrunnerHackKind.PortBreach
            && disruption.LifeStage < ComponentLifeStage.Stopping)
            RemCompDeferred<NetrunnerDisruptionComponent>(uid);
    }

    private void RestorePortBreachAccess(EntityUid uid)
    {
        if (!_portBreachQuery.TryComp(uid, out var breach))
            return;

        var readerEntity = breach.ReaderEntity;
        var saved = breach.SavedAccessLists;
        RemComp<NetrunnerPortBreachComponent>(uid);

        if (_accessReaderQuery.TryComp(readerEntity, out var reader) && reader.AccessLists.Count == 0)
            _accessReader.TrySetAccesses((readerEntity, reader), saved);
    }

    private void OnValidateComputer(Entity<ComputerComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (args.Ability.Kind == NetrunnerHackKind.PortBreach)
        {
            args.Supported = true;
            args.Device = ent;
            args.Allowed = _power.IsPowered((ent.Owner, null))
                && !_tag.HasTag(ent.Owner, AccessBreakerImmuneTag)
                && _accessReader.GetMainAccessReader(ent.Owner, out var reader)
                && reader.Value.Comp.BreakOnAccessBreaker
                && reader.Value.Comp.AccessLists.Count > 0;
            return;
        }

        if (args.Ability.Kind == NetrunnerHackKind.RemoteConsole)
        {
            args.Supported = true;
            args.Device = ent;
            args.Allowed = CanOpenRemoteConsole(args.User, ent.Owner, out _, silent: true);
        }
    }


    private bool CanOpenRemoteConsole(EntityUid user, EntityUid target, out ActivatableUIComponent activatable, bool silent)
    {
        activatable = default!;
        if (!_power.IsPowered((target, null))
            || !_activatableUiQuery.TryComp(target, out var uiComp)
            || uiComp.Key == null
            || !_ui.HasUi(target, uiComp.Key))
            return false;

        if (uiComp.AdminOnly && !_adminManager.IsAdmin(user))
            return false;

        if (uiComp.RequiresComplex && !_actionBlocker.CanComplexInteract(user))
            return false;

        if (uiComp.InHandsOnly)
            return false;

        if (uiComp.SingleUser && uiComp.CurrentSingleUser != null && uiComp.CurrentSingleUser != user)
            return false;

        if (_biocodeQuery.TryComp(target, out var biocode) && !_biocode.CanUse(user, biocode.Factions))
            return false;

        var userAttempt = new UserOpenActivatableUIAttemptEvent(user, target, silent);
        RaiseLocalEvent(user, userAttempt);
        if (userAttempt.Cancelled)
            return false;

        var openAttempt = new ActivatableUIOpenAttemptEvent(user, silent);
        RaiseLocalEvent(target, openAttempt);
        if (openAttempt.Cancelled)
            return false;

        activatable = uiComp;
        return true;
    }

    private bool TryApplyPortBreachAccess(EntityUid target, EntityUid user, NetrunnerAbilityPrototype ability)
    {
        if (!_power.IsPowered((target, null))
            || _tag.HasTag(target, AccessBreakerImmuneTag)
            || !_accessReader.GetMainAccessReader(target, out var reader)
            || !reader.Value.Comp.BreakOnAccessBreaker
            || reader.Value.Comp.AccessLists.Count == 0)
            return false;

        var savedAccess = new List<HashSet<ProtoId<AccessLevelPrototype>>>(reader.Value.Comp.AccessLists.Count);
        foreach (var list in reader.Value.Comp.AccessLists)
            savedAccess.Add(new HashSet<ProtoId<AccessLevelPrototype>>(list));

        var emagEv = new GotEmaggedEvent(user, EmagType.Access);
        RaiseLocalEvent(target, ref emagEv);
        if (!emagEv.Handled)
            return false;

        // Fish-start: Видимый эффект дешифратора, полностью локальный звук и временное снятие доступа.
        Spawn(PortBreachSparksEffect, Transform(target).Coordinates);
        _audio.PlayGlobal(PortBreachSparksSound, user);
        _popup.PopupEntity(Loc.GetString("emag-success", ("target", Identity.Entity(target, EntityManager))),
            target, user, PopupType.Medium);

        if (ability.Duration > TimeSpan.Zero)
        {
            var breach = EnsureComp<NetrunnerPortBreachComponent>(target);
            breach.ReaderEntity = reader.Value.Owner;
            breach.SavedAccessLists = savedAccess;
            Suppress(target, ability);
        }
        // Fish-end

        return true;
    }

    private void OnApplyComputer(Entity<ComputerComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        if (args.Ability.Kind == NetrunnerHackKind.PortBreach)
        {
            args.Applied = TryApplyPortBreachAccess(ent.Owner, args.User, args.Ability);
            return;
        }

        if (args.Ability.Kind == NetrunnerHackKind.RemoteConsole)
        {
            if (!CanOpenRemoteConsole(args.User, ent.Owner, out var activatable, silent: false)
                || !_userQuery.TryComp(args.User, out var userState))
                return;

            userState.RemoteUiTarget = ent.Owner;
            userState.RemoteUiEndsAt = _timing.CurTime + args.Ability.Duration;
            Dirty(args.User, userState);

            var beforeOpen = new BeforeActivatableUIOpenEvent(args.User);
            RaiseLocalEvent(ent.Owner, beforeOpen);

            args.Applied = _ui.TryOpenUi(ent.Owner, activatable.Key!, args.User);
            if (!args.Applied)
            {
                userState.RemoteUiTarget = null;
                userState.RemoteUiEndsAt = TimeSpan.Zero;
                Dirty(args.User, userState);
                return;
            }

            _activatableUi.SetCurrentSingleUser(ent.Owner, args.User, activatable);
            var afterOpen = new AfterActivatableUIOpenEvent(args.User);
            RaiseLocalEvent(ent.Owner, afterOpen);
        }
    }

    private bool IsHackablePowerNode(EntityUid uid)
    {
        if (_smesQuery.HasComp(uid) || _powerSupplierQuery.HasComp(uid))
            return false;
        return _apcQuery.HasComp(uid) || (_netBatteryQuery.HasComp(uid) && _dischargerQuery.HasComp(uid));
    }

    private void OnValidatePowerReceiver(Entity<ApcPowerReceiverComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (args.Ability.Kind != NetrunnerHackKind.PowerCut)
            return;
        if (_apcQuery.HasComp(ent) || _netBatteryQuery.HasComp(ent)
            || _smesQuery.HasComp(ent) || _powerSupplierQuery.HasComp(ent))
            return;

        args.Supported = true;
        args.Device = ent;
        args.Allowed = !ent.Comp.PowerDisabled
            && _power.IsPowered((ent.Owner, ent.Comp))
            && !_disruptionQuery.HasComp(ent);
    }

    private void OnApplyPowerReceiver(Entity<ApcPowerReceiverComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        if (args.Ability.Kind != NetrunnerHackKind.PowerCut)
            return;
        if (_apcQuery.HasComp(ent) || _netBatteryQuery.HasComp(ent)
            || _smesQuery.HasComp(ent) || _powerSupplierQuery.HasComp(ent)
            || ent.Comp.PowerDisabled || !_power.IsPowered((ent.Owner, ent.Comp))
            || _disruptionQuery.HasComp(ent))
            return;

        _power.SetPowerDisabled(ent.Owner, true, ent.Comp);
        Suppress(ent.Owner, args.Ability);
        args.Applied = true;
    }

    private void OnValidatePowerNode(Entity<PowerNetworkBatteryComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (args.Ability.Kind is not (NetrunnerHackKind.PowerCut or NetrunnerHackKind.GridOverload))
            return;
        if (!IsHackablePowerNode(ent.Owner))
            return;

        args.Supported = true;
        args.Device = ent;
        if (_disruptionQuery.HasComp(ent))
        {
            args.Allowed = false;
            return;
        }

        if (_apcQuery.TryComp(ent, out var apc))
            args.Allowed = apc.MainBreakerEnabled;
        else
            args.Allowed = ent.Comp.CanDischarge;
    }

    private void OnApplyPowerNode(Entity<PowerNetworkBatteryComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        if (args.Ability.Kind is not (NetrunnerHackKind.PowerCut or NetrunnerHackKind.GridOverload))
            return;
        if (!IsHackablePowerNode(ent.Owner) || _disruptionQuery.HasComp(ent))
            return;

        if (args.Ability.Kind == NetrunnerHackKind.GridOverload)
        {
            // Fish-edit: Перегрузка сети вызывает ЭМИ радиусом 4 клетки и отключает сам узел без его уничтожения.
            _emp.EmpPulse(_transform.GetMapCoordinates(ent.Owner), 4f, 50000f, args.Ability.Duration, args.User);
        }

        if (_apcQuery.TryComp(ent, out var apc))
        {
            if (apc.MainBreakerEnabled)
                _apc.ApcToggleBreaker(ent.Owner, apc, ent.Comp);
            Suppress(ent.Owner, args.Ability);
            args.Applied = true;
            return;
        }

        if (ent.Comp.CanDischarge || args.Ability.Kind == NetrunnerHackKind.GridOverload)
        {
            ent.Comp.CanDischarge = false;
            Suppress(ent.Owner, args.Ability);
            args.Applied = true;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_nextUpdate > _timing.CurTime)
            return;
        _nextUpdate = _timing.CurTime + TimeSpan.FromSeconds(0.25);
        var query = EntityQueryEnumerator<NetrunnerDisruptionComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            if (component.EndsAt <= _timing.CurTime)
                RemCompDeferred<NetrunnerDisruptionComponent>(uid);
        }
        var audits = EntityQueryEnumerator<NetrunnerAuditComponent>();
        while (audits.MoveNext(out var uid, out var audit))
        {
            PruneAudit(audit);
            if (audit.Entries.Count == 0)
                RemCompDeferred<NetrunnerAuditComponent>(uid);
        }
    }

    private void OnForensicScanAudit(Entity<NetrunnerAuditComponent> ent, ref NetrunnerForensicScanEvent args)
    {
        PruneAudit(ent.Comp);
        foreach (var entry in ent.Comp.Entries)
        {
            if (!entry.Success)
                continue;
            args.Anomalies.Add(Loc.GetString("fish-netrunner-log-entry",
                ("time", $"{(int)entry.Time.TotalHours:00}:{entry.Time.Minutes:00}:{entry.Time.Seconds:00}"),
                ("program", Loc.GetString(entry.Kind.GetLocId())),
                ("target", entry.Target),
                ("result", Loc.GetString("fish-netrunner-log-success"))));
        }
    }

    private bool TryApplyExpandedProgram(EntityUid target, EntityUid device, EntityUid user,
        NetrunnerAbilityPrototype ability)
    {
        if (!CanAffectCombatTarget(target, ability.Kind, out var current) || current != device)
            return false;
        switch (ability.Kind)
        {
            case NetrunnerHackKind.GripShock:
                return _hands.TryDrop((target, null), checkActionBlocker: false);
            case NetrunnerHackKind.NeuralStatic:
                if (!_staminaQuery.TryComp(target, out var stamina) || stamina.Critical)
                    return false;
                var beforeStamina = stamina.StaminaDamage;
                var wasCritical = stamina.Critical;
                _stamina.TakeStaminaDamage(target, ability.StaminaDamage, stamina, source: user, visual: false);
                return stamina.StaminaDamage > beforeStamina || (!wasCritical && stamina.Critical);
            case NetrunnerHackKind.ThermalSurge:
                if (_temperatureQuery.TryComp(target, out var body) && body.HeatCapacity > 0)
                    return _temperature.ChangeHeat((target, body), ability.TemperatureIncrease * body.HeatCapacity, ignoreHeatResistance: true) > 0;
                if ((_borgQuery.HasComp(target) || IsMechTarget(target)) && _damageableQuery.HasComp(target))
                    return _damageable.TryChangeDamage((target, null), ability.Damage, ignoreResistances: true, origin: user);
                return false;
            case NetrunnerHackKind.BatteryDrain:
                return TryDrainBattery(target, device, ability.ChargeFraction);
            default:
                return false;
        }
    }

    private bool TryGetDrainBattery(EntityUid target, out EntityUid device, out EntityUid researchTarget)
    {
        device = default;
        researchTarget = target;
        if (_mechQuery.TryComp(target, out var mech))
        {
            if (mech.Broken || mech.Energy <= FixedPoint2.Zero || mech.MaxEnergy <= FixedPoint2.Zero
                || mech.BatterySlot.ContainedEntity is not { } mechBattery)
                return false;
            device = mechBattery;
            researchTarget = target;
            return true;
        }
        var source = target;
        if (!IsSyntheticTarget(target) && !_batteryAmmoQuery.HasComp(target))
        {
            if (!_hands.TryGetActiveItem((target, null), out var gun) || !_batteryAmmoQuery.HasComp(gun))
                return false;
            source = gun.Value;
        }
        if (!_powerCell.TryGetBatteryFromSlotOrEntity((source, null), out var battery)
            || _battery.GetCharge(battery.Value.Owner).Charge <= 0)
            return false;
        device = battery.Value.Owner;
        researchTarget = source;
        return true;
    }

    private bool TryDrainBattery(EntityUid target, EntityUid device, float fraction)
    {
        if (!TryGetDrainBattery(target, out var battery, out _) || battery != device)
            return false;
        if (_mechQuery.TryComp(target, out var mech) && !mech.Broken && mech.BatterySlot.ContainedEntity == device)
        {
            var drain = FixedPoint2.Min(mech.Energy, mech.MaxEnergy * Math.Clamp(fraction, 0, 1f));
            return drain > FixedPoint2.Zero && _mech.TryChangeEnergy(target, -drain, mech);
        }
        var charge = _battery.GetCharge(device);
        return _battery.UseCharge((device, null), Math.Min(charge.Charge,
            charge.MaxCharge * Math.Clamp(fraction, 0, 1f))) != 0;
    }

    private void OnValidateAudit(Entity<NetrunnerAuditComponent> ent, ref NetrunnerValidateHackEvent args)
    {
        if (args.Ability.Kind != NetrunnerHackKind.EraseTrace)
            return;
        args.Supported = true;
        args.Device = ent;
        foreach (var entry in ent.Comp.Entries)
        {
            if (entry.Success && (ent.Comp.Retention == null || entry.Time + ent.Comp.Retention > _timing.CurTime))
            {
                args.Allowed = true;
                break;
            }
        }
    }

    private void OnApplyAudit(Entity<NetrunnerAuditComponent> ent, ref NetrunnerApplyHackEvent args)
    {
        if (args.Ability.Kind != NetrunnerHackKind.EraseTrace)
            return;
        ent.Comp.Entries.Clear();
        args.Applied = true;
    }

    private void PruneAudit(NetrunnerAuditComponent audit)
    {
        if (audit.Retention is not { } retention)
            return;
        while (audit.Entries.Count > 0 && audit.Entries[0].Time + retention <= _timing.CurTime)
            audit.Entries.RemoveAt(0);
    }
}
