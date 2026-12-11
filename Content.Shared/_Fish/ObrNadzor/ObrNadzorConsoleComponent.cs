using Content.Shared.AlertLevel;
using Content.Shared.DeviceNetwork;
using Content.Shared.Radio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.ObrNadzor;

/// <summary>
/// Консоль надзора ОСО: удалённый надзор за станцией через камеры, мониторинг экипажа и перехват радиоканалов.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ObrNadzorConsoleComponent : Component
{
    [DataField]
    public TimeSpan BlackoutDuration = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Задержка после окончания блэкаута перед активацией дополнительного кода «Надзор».
    /// </summary>
    [DataField]
    public TimeSpan OversightDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Дополнительный уровень тревоги "Надзор", вводимый с задержкой после окончания блэкаута при взятии контроля.
    /// </summary>
    [DataField]
    public ProtoId<AlertLevelPrototype> OversightAlertLevel = "FishNadzor";

    /// <summary>
    /// Радиоканалы, которые прослушивает оператор консоли на станции (аналогично ИИ станции).
    /// </summary>
    [DataField]
    public HashSet<ProtoId<RadioChannelPrototype>> ObservedRadioChannels = new()
    {
        "Binary",
        "Common",
        "Command",
        "Engineering",
        "Law",
        "Medical",
        "Science",
        "Security",
        "Service",
        "Supply",
    };

    /// <summary>
    /// Прототипы станций, доступных для надзора.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> StationWhitelist = new() { "StandardNanotrasenStation" };

    /// <summary>
    /// Оператор активной сессии удалённого контроля.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? OperatorBody;

    /// <summary>
    /// Станция, выбранная для контроля.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? TargetStation;

    /// <summary>
    /// Активна ли сессия удалённого контроля на консоли.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool SessionActive;

    /// <summary>
    /// Текущая просматриваемая камера на целевой станции.
    /// </summary>
    [ViewVariables]
    public EntityUid? ActiveCamera;

    /// <summary>
    /// Сетевой адрес текущей активной камеры.
    /// </summary>
    [ViewVariables]
    public string ActiveCameraAddress = string.Empty;

    /// <summary>
    /// Выбранная подсеть камер целевой станции.
    /// </summary>
    [ViewVariables]
    public ProtoId<DeviceFrequencyPrototype>? ActiveSubnet;

    /// <summary>
    /// Игроки, у которых сейчас открыт интерфейс консоли и подключён обзор активной камеры.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> ActiveViewers = new();
}

/// <summary>
/// Маркер активной сессии надзора на операторе: связь с консолью и action снятия контроля.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ObrNadzorSessionComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Console;

    [ViewVariables, AutoNetworkedField]
    public EntityUid? ReleaseAction;

    /// <summary>
    /// Защита от рекурсии при штатном завершении сессии.
    /// </summary>
    [ViewVariables]
    public bool Ending;
}

/// <summary>
/// Хранит временный перехват станционных радиоканалов, выданный оператору консоли надзора на время активной сессии.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ObrNadzorOperatorComponent : Component
{
    /// <summary>
    /// Консоль надзора, управляющая этой сессией оператора.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid Console;

    /// <summary>
    /// Целевая станция, каналы которой перехватывает оператор.
    /// </summary>
    [ViewVariables]
    public EntityUid? TargetStation;

    [ViewVariables]
    public bool HadIntrinsicRadioReceiver;

    [ViewVariables]
    public bool HadActiveRadio;

    [ViewVariables]
    public HashSet<ProtoId<RadioChannelPrototype>> ObservedChannels = new();

    [ViewVariables]
    public HashSet<ProtoId<RadioChannelPrototype>> PreviousChannels = new();

    [ViewVariables]
    public bool PreviousReceiveAllChannels;

    [ViewVariables]
    public bool PreviousGlobalReceive;
}
