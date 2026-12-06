using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.Body;

/// <summary>
/// Replaces matching limbs on spawn with the specified cyberlimb entity prototypes.
/// </summary>
[RegisterComponent]
public sealed partial class AutoCyberLimbsComponent : Component
{
    /// <summary>
    /// Mapping of surgery limb slot name (e.g. "left arm", "right arm") to cyberlimb entity prototype ID.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<string, EntProtoId> Limbs = new();
}
