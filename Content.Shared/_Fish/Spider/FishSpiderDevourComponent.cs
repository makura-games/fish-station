using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Fish.Spider;

/// <summary>
/// Позволяет пауку высасывать сытость и жажду из трупов гуманоидов.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(FishSpiderDevourSystem))]
public sealed partial class FishSpiderDevourComponent : Component
{
    /// <summary>
    /// Прототип действия пожрания трупа.
    /// </summary>
    [DataField]
    public EntProtoId Action = "FishActionSpiderDevour";

    /// <summary>
    /// Сущность выданного действия.
    /// </summary>
    [AutoNetworkedField]
    public EntityUid? ActionEntity;

    /// <summary>
    /// Интервал между тиками пожрания.
    /// </summary>
    [DataField]
    public TimeSpan DevourInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Количество голода и жажды, списываемое с цели за один тик (и минимальный требуемый остаток у цели).
    /// </summary>
    [DataField]
    public float TargetDrainAmount = 2f;

    /// <summary>
    /// Количество голода, восполняемое пауку за один тик.
    /// </summary>
    [DataField]
    public float HungerGainAmount = 1f;

    /// <summary>
    /// Количество жажды, восполняемое пауку за один тик.
    /// </summary>
    [DataField]
    public float ThirstGainAmount = 1f;

    /// <summary>
    /// Звук, проигрываемый на каждом тике пожрания.
    /// </summary>
    [DataField]
    public SoundSpecifier? DevourSound = new SoundPathSpecifier("/Audio/Effects/bite.ogg", AudioParams.Default.WithVolume(-4f));
}

/// <summary>
/// Событие активации действия пожрания трупа гуманоида.
/// </summary>
public sealed partial class FishSpiderDevourActionEvent : EntityTargetActionEvent;

/// <summary>
/// Событие завершения одного тика DoAfter при пожрании трупа гуманоида.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class FishSpiderDevourDoAfterEvent : SimpleDoAfterEvent;
