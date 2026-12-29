using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Fish.NPC;

/// <summary>
/// Режимный мозг враждебного NPC: отряд, CQB/CQC, укрытия, слух и связь.
/// Старый HTN остаётся на сущности и выключается, пока мозг активен.
/// Состояние нужно только серверу, поэтому компонент не реплицируется.
/// </summary>
[RegisterComponent]
public sealed partial class FishNpcBrainComponent : Component
{
    /// <summary>
    /// Базовая доктрина до назначения роли в отряде.
    /// </summary>
    [DataField]
    public FishNpcDoctrine Doctrine = FishNpcDoctrine.Assault;

    /// <summary>
    /// Текущий боевой режим мозга.
    /// </summary>
    [ViewVariables]
    public FishNpcMode Mode = FishNpcMode.Idle;

    /// <summary>
    /// Роль бойца в отряде.
    /// </summary>
    [ViewVariables]
    public FishNpcSquadRole Role = FishNpcSquadRole.Rifleman;

    /// <summary>
    /// Текущая боевая цель.
    /// </summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>
    /// Идентификатор отряда. 0 означает, что NPC ещё не в группе.
    /// </summary>
    [ViewVariables]
    public int SquadId;

    /// <summary>
    /// Последняя известная точка угрозы: видимая цель или направление входящего огня.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? ThreatCoordinates;

    /// <summary>
    /// Последний, кто нанёс урон или чей выстрел был услышан.
    /// </summary>
    [ViewVariables]
    public EntityUid? LastAttacker;

    /// <summary>
    /// Когда <see cref="LastAttacker"/> был подтверждён уроном или слухом. Исключение без LOS действует только в пределах памяти угрозы.
    /// </summary>
    [ViewVariables]
    public TimeSpan LastAttackerAt;

    /// <summary>
    /// Выбранная точка укрытия.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? CoverCoordinates;

    /// <summary>
    /// Тактическая точка движения: фланг, сбор или приказ связного.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? MoveTarget;

    /// <summary>
    /// Когда NPC последний раз получал урон.
    /// </summary>
    [ViewVariables]
    public TimeSpan LastDamagedAt;

    /// <summary>
    /// До какого времени держится память об угрозе без новой цели.
    /// </summary>
    [ViewVariables]
    public TimeSpan ThreatMemoryUntil;

    /// <summary>
    /// Когда мозг снова выбирает цель и режим.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextThink;

    /// <summary>
    /// Когда снова слушать выстрелы. Интервал короче окна свежести LastFire.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextHear;

    /// <summary>
    /// Когда снова проверять щит, утилиты и дым. Эти обходы дороже самого движения.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextGearCheck;

    /// <summary>
    /// Когда можно снова проверять, закрывает ли дым линию до цели.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextSmokeCheck;

    /// <summary>
    /// Цель, для которой посчитан <see cref="CachedTargetInSmoke"/>.
    /// </summary>
    [ViewVariables]
    public EntityUid? CachedSmokeTarget;

    /// <summary>
    /// Кэшированный результат проверки дыма до текущей цели.
    /// </summary>
    [ViewVariables]
    public bool CachedTargetInSmoke;

    /// <summary>
    /// Мозг сам выключил HTN, поэтому при снятии компонента планировщик нужно вернуть.
    /// </summary>
    [ViewVariables]
    public bool RestoreHtn;

    /// <summary>
    /// Срок кэша проверки «стою ли я в укрытии от текущей угрозы».
    /// </summary>
    [ViewVariables]
    public TimeSpan NextCoverCheck;

    /// <summary>
    /// Кэшированный результат проверки укрытия для <see cref="CachedCoverCheckThreat"/>.
    /// </summary>
    [ViewVariables]
    public bool CachedInCover;

    /// <summary>
    /// Угроза, для которой посчитан <see cref="CachedInCover"/>. Отдельный ключ, чтобы поиск укрытия не подменял этот результат.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? CachedCoverCheckThreat;

    /// <summary>
    /// Угроза, для которой искали точку укрытия. Не совпадает с ключом проверки текущего укрытия.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? CachedCoverSearchThreat;

    /// <summary>
    /// Срок кэша поиска точки укрытия. Повторный дорогой поиск не чаще шага мышления.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextCoverSearch;

    /// <summary>
    /// Удалось ли найти пригодную точку укрытия для <see cref="CachedCoverSearchThreat"/>.
    /// </summary>
    [ViewVariables]
    public bool CachedCoverFound;

    /// <summary>
    /// Кэшированная точка укрытия, если <see cref="CachedCoverFound"/> истинно.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates CachedCover;

    /// <summary>
    /// С какого кандидата продолжать проверку видимости, если бюджет LOS прошлого шага кончился.
    /// </summary>
    [ViewVariables]
    public int TargetLosCursor;

    /// <summary>
    /// Когда NPC снова может произнести реплику.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextSpeak;

    /// <summary>
    /// Ключ последней сказанной реплики, чтобы не повторять одну и ту же фразу подряд.
    /// </summary>
    [ViewVariables]
    public string LastSpokenKey = string.Empty;

    /// <summary>
    /// Когда можно сделать следующий выстрел очереди.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextShot;

    /// <summary>
    /// Когда можно снова бросить гранату или дым.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextGrenade;

    /// <summary>
    /// Когда медик может начать следующую перевязку.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextHeal;

    /// <summary>
    /// Сколько выстрелов осталось в текущей очереди.
    /// </summary>
    [ViewVariables]
    public int BurstRemaining;

    /// <summary>
    /// Сторона обхода: 1 или -1.
    /// </summary>
    [ViewVariables]
    public int FlankSide = 1;

    /// <summary>
    /// Союзник, которого медик лечит или тащит.
    /// </summary>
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

    /// <summary>
    /// До какого времени действует приказ связного.
    /// </summary>
    [ViewVariables]
    public TimeSpan OrderUntil;

    /// <summary>
    /// Радиус обычного зрения.
    /// </summary>
    [DataField]
    public float VisionRadius = 28f;

    /// <summary>
    /// Радиус поиска враждебных целей.
    /// </summary>
    [DataField]
    public float AggroVisionRadius = 35f;

    /// <summary>
    /// Радиус слуха выстрелов, речи и движения.
    /// </summary>
    [DataField]
    public float HearingRadius = 20f;

    /// <summary>
    /// Сколько секунд NPC помнит угрозу после последнего наблюдения.
    /// </summary>
    [DataField]
    public float ThreatMemorySeconds = 18f;

    /// <summary>
    /// Радиус сбора бойцов в один отряд.
    /// </summary>
    [DataField]
    public float SquadRadius = 14f;

    /// <summary>
    /// Верхняя граница размера отряда. 0 означает автоматический случайный размер по численности фракции.
    /// </summary>
    [DataField]
    public int SquadSize;

    /// <summary>
    /// Дистанция перехода в ближний огневой бой.
    /// </summary>
    [DataField]
    public float CqbRange = 6f;

    /// <summary>
    /// Дистанция перехода в рукопашную.
    /// </summary>
    [DataField]
    public float CqcRange = 1.6f;

    /// <summary>
    /// Доля здоровья, ниже которой боец отходит на восстановление.
    /// </summary>
    [DataField]
    public float RetreatHealthFraction = 0.35f;

    /// <summary>
    /// Радиус поиска укрытия.
    /// </summary>
    [DataField]
    public float CoverSearchRadius = 7f;

    /// <summary>
    /// Пауза между репликами NPC.
    /// </summary>
    [DataField]
    public float SpeakCooldownSeconds = 60f;

    /// <summary>
    /// Отключать планировщик HTN, пока мозг активен. Сам компонент HTN остаётся.
    /// </summary>
    [DataField]
    public bool DisableHtn = true;

    /// <summary>
    /// Экспедиционный бонус зрения уже применён.
    /// </summary>
    [ViewVariables]
    public bool ExpeditionVisionBoosted;

    /// <summary>
    /// NPC уже объявил сбор отряда.
    /// </summary>
    [ViewVariables]
    public bool AnnouncedSquad;

    /// <summary>
    /// Тяжёлая доктрина уже определена по прототипу или компоненту.
    /// </summary>
    [ViewVariables]
    public bool HeavyDoctrineResolved;

    /// <summary>
    /// Стиль поведения фракции: пираты, советы, синтетики или общий.
    /// </summary>
    [ViewVariables]
    public FishNpcFactionStyle FactionStyle = FishNpcFactionStyle.Generic;

    /// <summary>
    /// Стиль фракции уже разобран.
    /// </summary>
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
