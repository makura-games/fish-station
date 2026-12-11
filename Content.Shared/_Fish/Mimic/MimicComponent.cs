using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.Mimic;

/// <summary>
/// Marks an entity as a mimic capable of ambushing players, disguising as structures/storages,
/// and optionally reproducing (for Prime mimics).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class MimicComponent : Component
{
    /// <summary>
    /// Prototype ID of the entity whose appearance this mimic is currently copying.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? DisguiseProto;

    /// <summary>
    /// Whether the mimic is currently dormant (waiting in ambush).
    /// While dormant, interacting with or attacking it triggers an immediate ambush pounce.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsDormant = true;

    /// <summary>
    /// Whether this mimic is a Prime mimic (can disguise and reproduce).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsPrime;

    [DataField]
    public EntProtoId? JumpAction = "FishActionMimicJumpWeakFish";

    [DataField, AutoNetworkedField]
    public EntityUid? JumpActionEntity;

    [DataField]
    public EntProtoId? DisguiseAction;

    [DataField, AutoNetworkedField]
    public EntityUid? DisguiseActionEntity;

    [DataField]
    public EntProtoId? ReproduceAction;

    [DataField, AutoNetworkedField]
    public EntityUid? ReproduceActionEntity;

    /// <summary>
    /// Maximum distance in tiles for the jump/pounce ability.
    /// </summary>
    [DataField]
    public float MaxJumpDistance = 4f;

    /// <summary>
    /// Throw speed when pouncing.
    /// </summary>
    [DataField]
    public float JumpThrowSpeed = 7f;

    /// <summary>
    /// How long a target is paralyzed/knocked down when hit by a mimic pounce.
    /// </summary>
    [DataField]
    public TimeSpan ParalyzeTime = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Damage dealt when hitting a target with the jump/pounce ability.
    /// </summary>
    [DataField]
    public DamageSpecifier ThrowDamage = new()
    {
        DamageDict =
        {
            ["Piercing"] = 10,
        },
    };

    /// <summary>
    /// Search radius for finding a nearby structure/storage to turn into a mimic.
    /// </summary>
    [DataField]
    public float ReproduceRadius = 3f;

    /// <summary>
    /// Number of mimics already spawned by this Prime mimic.
    /// </summary>
    [DataField]
    public int ReproduceSpawnedCount;

    /// <summary>
    /// Maximum number of mimics this Prime mimic can spawn.
    /// </summary>
    [DataField]
    public int MaxReproduceCount = 5;

    /// <summary>
    /// Prototype spawned by the reproduce ability.
    /// </summary>
    [DataField]
    public EntProtoId SpawnedChildProto = "FishMobMimicFish";

    /// <summary>
    /// Tracks whether the current pounce throw has already hit a living mob.
    /// </summary>
    [DataField]
    public bool PounceHitConsumed;

    /// <summary>
    /// Optional sound played when ambushing or pouncing.
    /// </summary>
    [DataField]
    public SoundSpecifier? AmbushSound;
}
