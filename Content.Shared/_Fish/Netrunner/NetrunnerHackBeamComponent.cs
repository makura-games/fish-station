using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._Fish.Netrunner;

/// <summary>Active local hack beam rendered between the netrunner and their target while not in a chair.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class NetrunnerHackBeamComponent : Component
{
    [AutoNetworkedField] public EntityUid? Target;
    [AutoNetworkedField] public EntityCoordinates? TargetCoordinates;
}
