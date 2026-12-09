using Content.Shared.Radio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.ObrNadzor;

/// <summary>
/// Tracks temporary Station AI eye capabilities and radio monitoring granted to a DSO surveillance operator
/// during an active remote observation session.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ObrNadzorOperatorComponent : Component
{
    /// <summary>
    /// Surveillance console controlling this operator session.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid Console;

    /// <summary>
    /// Remote eye entity used by this operator.
    /// </summary>
    [ViewVariables]
    public EntityUid? Eye;

    [ViewVariables]
    public bool AddedStationAiHeld;

    [ViewVariables]
    public bool AddedIgnoreUiRange;

    [ViewVariables]
    public bool AddedShowElectrocutionHud;

    [ViewVariables]
    public bool AddedShowJobIcons;

    [ViewVariables]
    public bool AddedShowCrewIcons;

    [ViewVariables]
    public bool AddedShowSatiationIcons;

    [ViewVariables]
    public bool AddedShowHealthIcons;

    [ViewVariables]
    public bool AddedShowHealthBars;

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
