using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.NPC;

/// <summary>
/// Виртуальное снаряжение экспедиционного NPC. Предметы не лежат в инвентаре и не выпадают игрокам.
/// </summary>
[RegisterComponent]
public sealed partial class FishNpcVirtualStorageComponent : Component
{
    public const string ContainerId = "fish_npc_virtual";

    /// <summary>
    /// Слоты снаряжения. Если список пуст, система заполняет стандартный набор экспедиции.
    /// </summary>
    [DataField]
    public List<FishNpcVirtualSlot> Slots = new();
}

/// <summary>
/// Один восстанавливаемый запас виртуального хранилища.
/// </summary>
[DataDefinition]
public sealed partial class FishNpcVirtualSlot
{
    [DataField(required: true)]
    public FishNpcVirtualItemKind Kind;

    /// <summary>
    /// Прототип предмета, который создаётся только внутри скрытого контейнера.
    /// </summary>
    [DataField]
    public EntProtoId? Item;

    /// <summary>
    /// Запасной снаряд, если у моба нет готового действия.
    /// </summary>
    [DataField]
    public EntProtoId? Projectile;

    [DataField]
    public int MaxCharges = 1;

    [DataField]
    public float RechargeSeconds = 30f;

    [ViewVariables]
    public int Charges;

    [ViewVariables]
    public TimeSpan NextRecharge;

    /// <summary>
    /// Уже созданный виртуальный предмет этого слота.
    /// </summary>
    [ViewVariables]
    public EntityUid? Spawned;
}

public enum FishNpcVirtualItemKind : byte
{
    Ammo = 0,
    Grenade = 1,
    Smoke = 2,
    Medical = 3,
    Shield = 4,
    Bola = 5,
    Stun = 6,
}
