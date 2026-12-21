using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Fish.NPC;

/// <summary>
/// Режимный мозг враждебного NPC: отряд, CQB/CQC, укрытия, слух и связь.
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
    public TimeSpan ThreatMemoryUntil;

    [ViewVariables]
    public TimeSpan NextThink;

    /// <summary>
    /// Мозг сам выключил HTN, поэтому при снятии компонента планировщик нужно вернуть.
    /// </summary>
    [ViewVariables]
    public bool RestoreHtn;

    /// <summary>
    /// Поиск укрытия дорогой, поэтому повторный луч не чаще шага мышления.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextCoverCheck;

    [ViewVariables]
    public bool CachedInCover;

    [ViewVariables]
    public EntityCoordinates? CachedCoverThreat;

    [ViewVariables]
    public TimeSpan NextCoverSearch;

    [ViewVariables]
    public bool CachedCoverFound;

    [ViewVariables]
    public EntityCoordinates CachedCover;

    [ViewVariables]
    public TimeSpan NextSpeak;

    [ViewVariables]
    public string LastSpokenKey = string.Empty;

    [ViewVariables]
    public TimeSpan NextShot;

    [ViewVariables]
    public TimeSpan NextGrenade;

    [ViewVariables]
    public TimeSpan NextHeal;

    [ViewVariables]
    public int BurstRemaining;

    [ViewVariables]
    public int FlankSide = 1;

    [ViewVariables]
    public EntityUid? HealTarget;

    /// <summary>
    /// Пока идёт перевязка, медик стоит на месте, иначе do-after срывается движением.
    /// </summary>
    [ViewVariables]
    public TimeSpan HealBusyUntil;

    /// <summary>
    /// Приказ связного держится несколько секунд, иначе обычный выбор режима сразу его снимает.
    /// </summary>
    [ViewVariables]
    public FishNpcMode? OrderedMode;

    [ViewVariables]
    public TimeSpan OrderUntil;

    [DataField]
    public float VisionRadius = 28f;

    [DataField]
    public float AggroVisionRadius = 35f;

    [DataField]
    public float HearingRadius = 20f;

    [DataField]
    public float ThreatMemorySeconds = 18f;

    [DataField]
    public float SquadRadius = 14f;

    /// <summary>
    /// Верхняя граница размера отряда. 0 означает автоматический случайный размер по численности фракции.
    /// </summary>
    [DataField]
    public int SquadSize;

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

    [ViewVariables]
    public bool HeavyDoctrineResolved;

    [ViewVariables]
    public FishNpcFactionStyle FactionStyle = FishNpcFactionStyle.Generic;

    [ViewVariables]
    public bool FactionStyleResolved;
}

[Serializable, NetSerializable]
public enum FishNpcDoctrine : byte
{
    /// <summary>Давит, сближается, CQB/CQC.</summary>
    Assault = 0,

    /// <summary>Держит проход, работает от укрытия.</summary>
    Defense = 1,

    /// <summary>Тяжёлый корпус: дистанция, очередь, без рывка в CQC.</summary>
    Heavy = 2,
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
    Flank = 13,
    Reload = 14,
    Peek = 15,
    Assault = 16,
    Medic = 17,
    Regroup = 18,
    Breach = 19,
    SquadRetreat = 20,
    Patrol = 21,
    Recover = 22,
    Drag = 23,
}

[Serializable, NetSerializable]
public enum FishNpcFactionStyle : byte
{
    Generic = 0,
    Pirate = 1,
    Soviet = 2,
    Silicon = 3,
}

[Serializable, NetSerializable]
public enum FishNpcSquadRole : byte
{
    Leader = 0,
    Rifleman = 1,
    Support = 2,
    Rear = 3,
    Messenger = 4,
    Assault = 5,
    Medic = 6,
}
