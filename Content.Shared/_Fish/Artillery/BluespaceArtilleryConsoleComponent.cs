using Content.Shared._Sunrise.BluespaceArtillery;
using Content.Shared.DeviceLinking;
using Content.Shared.Maps;
using Content.Shared.GameTicking;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Map;

namespace Content.Shared._Fish.Artillery;

[RegisterComponent, NetworkedComponent]
[Access(typeof(SharedBluespaceArtillerySystem))]
public sealed partial class BluespaceArtilleryConsoleComponent : Component
{
	[DataField("linkingPort")]
	public string LinkingPort = "Artillery";
	
    [ViewVariables]
    public EntityUid? LinkedArtillery;
	
	[ViewVariables]
	public MapId? TargetMapId = null;

	[ViewVariables]
	public EntityUid? TargetStation = null;

	[ViewVariables]
	public EntityUid? TargetObject = null;

    [ViewVariables] 
	public ArtilleryVector2 TargetCoordinates;

    [DataField]
    public List<BluespaceArtilleryFireMode> FireModes = new();

    [ViewVariables]
    public int SelectedFireMode;

    [ViewVariables] 
	public bool PreviewEnabled = false;
}