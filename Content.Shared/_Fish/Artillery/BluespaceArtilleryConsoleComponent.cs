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

    /// <summary>
    /// Захваченная целевая сетка (объект) для автосопровождения при выстреле.
    /// </summary>
    [ViewVariables]
    public EntityUid? TargetObject = null;

    [ViewVariables] 
    public ArtilleryVector2 TargetCoordinates;

    /// <summary>
    /// Доступные режимы (пресеты) залпа, отображаемые в селекторе консоли.
    /// </summary>
    [DataField]
    public List<BluespaceArtilleryFireMode> FireModes = new();

    /// <summary>
    /// Индекс выбранного режима залпа из <see cref="FireModes"/>.
    /// </summary>
    [ViewVariables]
    public int SelectedFireMode;

    [ViewVariables] 
    public bool PreviewEnabled = false;
}