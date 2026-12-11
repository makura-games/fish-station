using Robust.Shared.Prototypes;

namespace Content.Server.Antag.Mimic;

public sealed partial class MobReplacementRuleComponent
{
    /// <summary>
    /// Prototype spawned for the first (Prime) mimic.
    /// </summary>
    [DataField]
    public EntProtoId PrimeProto = "FishMobMimicPrimeFish";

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
