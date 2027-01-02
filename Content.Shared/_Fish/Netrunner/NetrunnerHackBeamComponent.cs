using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._Fish.Netrunner;

/// <summary>Active local hack beam rendered between the netrunner and their target while not in a chair.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class NetrunnerHackBeamComponent : Component
{
    /// <summary>Target entity for single-target hack beam rendering.</summary>
    [AutoNetworkedField] public EntityUid? Target;
    /// <summary>Fixed target coordinates for area hack beam rendering.</summary>
    [AutoNetworkedField] public EntityCoordinates? TargetCoordinates;
    /// <summary>Whether the active script belongs to the combat category.</summary>
    [AutoNetworkedField] public bool IsCombat;
}
