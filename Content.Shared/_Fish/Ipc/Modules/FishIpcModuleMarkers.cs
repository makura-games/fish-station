using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.Ipc.Modules;

public enum FishIpcVisionKind : byte
{
    Medical,
    Security,
    Meson,
    Thermal,
}

/// <summary>Маркер хоста: полный EMP-иммунитет с просадкой половины батареи и снижением шока до 1.0.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcEmpScreenHostComponent : Component
{
    /// <summary>Множитель энергии EMP-урона (0 = полный иммунитет).</summary>
    [DataField]
    public float DamageMultiplier = 0f;

    /// <summary>Не выставлять Disabled на EmpPulse при установленном экране.</summary>
    [DataField]
    public bool BlockDisable = true;

    /// <summary>Доля текущего заряда батареи, сжигаемая при срабатывании экрана от EMP.</summary>
    [DataField]
    public float BatteryDrainFraction = 0.5f;

    /// <summary>Набор модификаторов урона с Shock = 1.0 на время работы модуля.</summary>
    [DataField]
    public ProtoId<DamageModifierSetPrototype> ModifierSetId = "FishIpcEmpScreen";

    /// <summary>Исходный набор модификаторов шасси до активации экрана.</summary>
    [ViewVariables]
    public ProtoId<DamageModifierSetPrototype>? StoredDamageModifierSetId;
}

/// <summary>Маркер хоста: ускоренная зарядка от ЛКП.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcApcAdapterHostComponent : Component
{
    /// <summary>Ускорение do-after (множитель времени).</summary>
    [DataField]
    public float DrinkSpeedFactor = 0.55f;

    [ViewVariables]
    public float? StoredDrinkSpeed;
}

/// <summary>Маркер хоста: фильтр радиации/мозгового урона.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcRadFilterHostComponent : Component
{
    /// <summary>Множитель Radiation / Cellular / Poison.</summary>
    [DataField]
    public float Coefficient = 0.35f;

    /// <summary>Кэш модификаторов, чтобы не аллоцировать набор на каждый удар.</summary>
    [ViewVariables]
    public DamageModifierSet? CachedModifiers;

    [ViewVariables]
    public float CachedCoefficient = float.NaN;
}

/// <summary>Маркер хоста: вокальный модулятор — рация работает на низком заряде.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcVocalModHostComponent : Component;

/// <summary>Маркер хоста: интерфейс проводов — доп. examine панелей.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcWireInterfaceHostComponent : Component;

/// <summary>Модуль пассивного хила (наноремонт / реактивный).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class FishIpcPassiveHealModuleComponent : Component
{
    [DataField(required: true)]
    public DamageSpecifier HealPerSecond = new();

    [DataField]
    public EntProtoId ToggleAction = "FishActionIpcToggleRepair";

    [DataField, AutoNetworkedField]
    public bool Enabled = true;

    [ViewVariables]
    public EntityUid? ToggleActionEntity;

    /// <summary>
    /// Накопитель дробного хила между тиками.
    /// Float, не FixedPoint2: на 30 тиках порция меньше 0.01 обрезается в ноль ещё до применения.
    /// </summary>
    [ViewVariables]
    public Dictionary<string, float> Accumulator = new();

    /// <summary>Лечение применяется раз в секунду, а не крохами каждый тик.</summary>
    [ViewVariables]
    public float ApplyTimer;

    [ViewVariables, AutoPausedField]
    public TimeSpan? LastAccumulateTime;
}

/// <summary>Модуль: выдаёт HUD/зрение на хост при установке.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FishIpcVisionModuleComponent : Component
{
    [DataField(required: true)]
    public FishIpcVisionKind Kind;

    [DataField]
    public EntProtoId ToggleAction = "FishActionIpcToggleVision";

    [DataField, AutoNetworkedField]
    public bool Enabled = true;

    [ViewVariables]
    public EntityUid? ToggleActionEntity;

    /// <summary>Компоненты, которые на шасси повесил этот модуль, а не экипировка.</summary>
    [ViewVariables]
    public bool OwnsEyeProtection;

    [ViewVariables]
    public bool OwnsHealthBars;

    [ViewVariables]
    public bool OwnsHealthIcons;

    [ViewVariables]
    public bool OwnsJobIcons;

    [ViewVariables]
    public bool OwnsMindShield;

    [ViewVariables]
    public bool OwnsCriminal;

    [ViewVariables]
    public bool OwnsThermal;
}

/// <summary>Модуль встроенного дефибриллятора.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcDefibModuleComponent : Component
{
    [DataField]
    public EntProtoId Action = "FishActionIpcDefib";

    [DataField]
    public float ChargeFraction = 0.4f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(90);

    [DataField]
    public TimeSpan DoAfter = TimeSpan.FromSeconds(4);

    [DataField]
    public DamageSpecifier ZapHeal = new()
    {
        DamageDict = { ["Asphyxiation"] = -40 }
    };

    [DataField]
    public SoundSpecifier? ChargeSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_charge.ogg");

    [DataField]
    public SoundSpecifier? ZapSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_zap.ogg");

    [DataField]
    public SoundSpecifier? SuccessSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_success.ogg");

    [DataField]
    public SoundSpecifier? FailureSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_failed.ogg");

    [DataField]
    public EntProtoId PadsPrototype = "FishIpcDefibPads";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [ViewVariables]
    public EntityUid? PadsEntity;

    [ViewVariables]
    public bool PadsActive;
}

/// <summary>Виртуальные/реальные накладки дефиба в руках КПБ.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcDefibPadsComponent : Component
{
    [DataField]
    public EntityUid? Module;
}

/// <summary>Модуль jumpstarter — выход из crit.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcJumpstarterModuleComponent : Component
{
    [DataField]
    public EntProtoId Action = "FishActionIpcJumpstarter";

    [DataField]
    public float ChargeFraction = 0.3f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(180);

    [DataField]
    public DamageSpecifier HealOnUse = new()
    {
        DamageDict =
        {
            ["Blunt"] = -15,
            ["Slash"] = -10,
            ["Piercing"] = -10,
            ["Heat"] = -10,
            ["Shock"] = -10,
        }
    };

    [ViewVariables]
    public EntityUid? ActionEntity;
}

/// <summary>Модуль инструмент-рука: спавнит один тул в руку.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcToolHandModuleComponent : Component
{
    [DataField]
    public EntProtoId ToolPrototype = "Multitool";

    [ViewVariables]
    public EntityUid? SpawnedTool;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcEmpScreenModuleComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcApcAdapterModuleComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcRadFilterModuleComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcVocalModModuleComponent : Component;

[RegisterComponent, NetworkedComponent]
public sealed partial class FishIpcWireInterfaceModuleComponent : Component;

/// <summary>
/// Кнопка вкл/выкл для модулей без собственного тумблера.
/// Выключенный модуль не даёт эффект и не тратит заряд.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FishIpcModulePowerToggleComponent : Component
{
    [DataField]
    public EntProtoId ToggleAction = "FishActionIpcToggleModule";

    [DataField, AutoNetworkedField]
    public bool Enabled = true;

    [ViewVariables]
    public EntityUid? ToggleActionEntity;
}
