using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.Mimic;

/// <summary>
/// Помечает сущность как мимика, способного устраивать засады, маскироваться под объекты
/// и (для Прайм-мимика) размножаться.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class MimicComponent : Component
{
    /// <summary>
    /// Идентификатор прототипа сущности, внешний вид которой сейчас копирует мимик.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? DisguiseProto;

    /// <summary>
    /// Находится ли мимик в спящем режиме засады.
    /// Пока мимик скрывается, любое взаимодействие или атака по нему немедленно запускает засадный прыжок.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsDormant = true;

    /// <summary>
    /// Является ли мимик Прайм-мимиком (умеет маскироваться и размножаться).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsPrime;

    /// <summary>
    /// Прототип действия прыжка.
    /// </summary>
    [DataField]
    public EntProtoId? JumpAction = "FishActionMimicJumpWeak";

    /// <summary>
    /// Сущность выданного действия прыжка.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? JumpActionEntity;

    /// <summary>
    /// Прототип действия маскировки (для Прайм-мимика).
    /// </summary>
    [DataField]
    public EntProtoId? DisguiseAction;

    /// <summary>
    /// Сущность выданного действия маскировки.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? DisguiseActionEntity;

    /// <summary>
    /// Прототип действия размножения (для Прайм-мимика).
    /// </summary>
    [DataField]
    public EntProtoId? ReproduceAction;

    /// <summary>
    /// Сущность выданного действия размножения.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ReproduceActionEntity;

    /// <summary>
    /// Максимальная дальность прыжка в тайлах.
    /// </summary>
    [DataField]
    public float MaxJumpDistance = 4f;

    /// <summary>
    /// Скорость броска при прыжке.
    /// </summary>
    [DataField]
    public float JumpThrowSpeed = 7f;

    /// <summary>
    /// Длительность паралича/оглушения цели при попадании прыжком мимика.
    /// </summary>
    [DataField]
    public TimeSpan ParalyzeTime = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Урон, наносимый цели при попадании прыжком.
    /// </summary>
    [DataField]
    public DamageSpecifier ThrowDamage = new()
    {
        DamageDict =
        {
            ["Piercing"] = 10,
        },
    };

    /// <summary>
    /// Радиус поиска ближайшего хранилища или торгового автомата для превращения в мимика.
    /// </summary>
    [DataField]
    public float ReproduceRadius = 3f;

    /// <summary>
    /// Количество обычных мимиков, уже созданных этим Прайм-мимиком.
    /// </summary>
    [ViewVariables]
    public int ReproduceSpawnedCount;

    /// <summary>
    /// Максимальное количество мимиков, которых может создать этот Прайм-мимик.
    /// </summary>
    [DataField]
    public int MaxReproduceCount = 5;

    /// <summary>
    /// Прототип сущности, создаваемой способностью размножения.
    /// </summary>
    [DataField]
    public EntProtoId SpawnedChildProto = "FishMobMimic";

    /// <summary>
    /// Отслеживает, было ли уже обработано попадание по живому существу в текущем прыжке.
    /// По умолчанию true, чтобы случайный бросок мимика не срабатывал как прыжок из засады.
    /// </summary>
    [ViewVariables]
    public bool PounceHitConsumed = true;

    /// <summary>
    /// Необязательный звук, проигрываемый при засаде или прыжке.
    /// </summary>
    [DataField]
    public SoundSpecifier? AmbushSound;
}
