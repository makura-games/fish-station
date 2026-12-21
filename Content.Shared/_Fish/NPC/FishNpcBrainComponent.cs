using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Fish.NPC;

/// <summary>
/// Режимный мозг враждебного NPC: отряд, CQB/CQC, укрытия и связь.
/// Старый HTN остаётся на сущности и выключается, пока мозг активен.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FishNpcBrainComponent : Component
{
    /// <summary>
    /// Базовая доктрина до назначения роли в отряде.
    /// </summary>
    [DataField, AutoNetworkedField]
    public FishNpcDoctrine Doctrine = FishNpcDoctrine.Assault;

    [ViewVariables, AutoNetworkedField]
    public FishNpcMode Mode = FishNpcMode.Idle;

    [ViewVariables, AutoNetworkedField]
    public FishNpcSquadRole Role = FishNpcSquadRole.Rifleman;

    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public int SquadId;

    /// <summary>
    /// Последняя известная точка угрозы: видимая цель или направление входящего огня.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? ThreatCoordinates;

    [ViewVariables]
    public EntityUid? LastAttacker;

    [ViewVariables]
    public EntityCoordinates? CoverCoordinates;

    [ViewVariables]
    public EntityCoordinates? MoveTarget;

    [ViewVariables]
    public TimeSpan LastDamagedAt;

    [ViewVariables]
    public TimeSpan NextThink;

    [ViewVariables]
    public TimeSpan NextSpeak;

    [ViewVariables]
    public string LastSpokenKey = string.Empty;

    [ViewVariables]
    public TimeSpan NextShot;

    [DataField]
    public float VisionRadius = 28f;

    [DataField]
    public float AggroVisionRadius = 35f;

    [DataField]
    public float SquadRadius = 14f;

    [DataField]
    public int SquadSize = 4;

    [DataField]
    public float CqbRange = 6f;

    [DataField]
    public float CqcRange = 1.6f;

    [DataField]
    public float RetreatHealthFraction = 0.35f;

    [DataField]
    public float CoverSearchRadius = 7f;

    [DataField]
    public float SpeakCooldownSeconds = 3.5f;

    /// <summary>
    /// Отключать планировщик HTN, пока мозг активен. Сам компонент HTN остаётся.
    /// </summary>
    [DataField]
    public bool DisableHtn = true;

    [ViewVariables]
    public bool ExpeditionVisionBoosted;

    [ViewVariables]
    public bool AnnouncedSquad;
}

[Serializable, NetSerializable]
public enum FishNpcDoctrine : byte
{
    /// <summary>Давит, сближается, CQB/CQC.</summary>
    Assault = 0,

    /// <summary>Держит проход, работает от укрытия.</summary>
    Defense = 1,
}

[Serializable, NetSerializable]
public enum FishNpcMode : byte
{
    Idle = 0,
    FormSquad = 1,
    Hunt = 2,
    TakeCover = 3,
    Suppress = 4,
    BlindSuppress = 5,
    CqbAdvance = 6,
    CqcMelee = 7,
    RetreatRegen = 8,
    HoldChoke = 9,
    Messenger = 10,
    Reinforce = 11,
    Search = 12,
}

[Serializable, NetSerializable]
public enum FishNpcSquadRole : byte
{
    Leader = 0,
    Rifleman = 1,
    Support = 2,
    Rear = 3,
    Messenger = 4,
}
