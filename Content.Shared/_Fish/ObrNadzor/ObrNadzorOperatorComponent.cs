using Content.Shared.Radio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.ObrNadzor;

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
