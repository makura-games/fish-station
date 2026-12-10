using Robust.Shared.Prototypes;

namespace Content.Server.Antag.Mimic;

/// <summary>
/// Replaces the relevant entities with mobs when the game rule is started.
/// </summary>
[RegisterComponent]
public sealed partial class MobReplacementRuleComponent : Component
{
    // If you want more components use generics, using a whitelist would probably kill the server iterating every single entity.

    [DataField]
    public EntProtoId Proto = "MobMimic";

    /// <summary>
    /// Prototype spawned for the first (Prime) mimic.
    /// </summary>
    [DataField]
    public EntProtoId PrimeProto = "MobMimicPrime";

    /// <summary>
    /// Minimum number of entities to replace per rule activation.
    /// </summary>
    [DataField]
    public int MinSpawns = 3;

    /// <summary>
    /// Maximum number of entities to replace per rule activation.
    /// </summary>
    [DataField]
    public int MaxSpawns = 6;

    /// <summary>
    /// Whether the first spawned mimic should be <see cref="PrimeProto"/>.
    /// </summary>
    [DataField]
    public bool SpawnPrime = true;
}
