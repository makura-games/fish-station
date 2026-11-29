using Robust.Shared.GameStates;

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
    public bool PreviousReceiveAllChannels;

    [ViewVariables]
    public bool PreviousGlobalReceive;
}
