using Content.Shared.AlertLevel;
using Content.Shared.Radio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.ObrNadzor;

/// <summary>
/// Консоль надзора ОСО: выбор маяка и сессионный удалённый контроль глазом (как abductor cams).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ObrNadzorConsoleComponent : Component
{
    [DataField]
    public EntProtoId RemoteEntityProto = "FishObrNadzorConsoleEye";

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
    /// Прототипы станций, доступных для надзора (как у abductor console).
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> StationWhitelist = new() { "StandardNanotrasenStation" };

    [ViewVariables, AutoNetworkedField]
    public NetEntity? RemoteEntity;

    [ViewVariables, AutoNetworkedField]
    public EntityUid? Opener;

    /// <summary>
    /// Оператор активной сессии удалённого контроля (тело у консоли).
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? OperatorBody;

    /// <summary>
    /// Выбранный маяк (цель для спавна глаза при takeover).
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? TargetBeacon;

    /// <summary>
    /// Станция, выбранная для наблюдения / контроля.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? TargetStation;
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
/// Маркер глаза надзора — при удалении снимает сессию с консоли.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ObrNadzorEyeComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Console;
}
