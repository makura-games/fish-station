using Content.Server._Fish.Store.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Store;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.Store.Components;

/// <summary>
/// Эксклюзивный для аплинка Синего Щита генератор случайных процентных скидок при инициализации магазина.
/// </summary>
[RegisterComponent, Access(typeof(FishStoreRandomDiscountSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class FishStoreRandomDiscountComponent : Component
{
    /// <summary>
    /// Фиксированное распределение количества скидок по категориям магазина.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<StoreCategoryPrototype>, int> CategoryDiscounts = new()
    {
        ["FishBlueShieldAutoGun"] = 1,
        ["FishBlueShieldLasers"] = 1,
        ["NTMedicine"] = 1,
        ["NTEngineering"] = 1,
        ["NTEquipment"] = 1,
        ["NTAmmo"] = 3,
    };

    /// <summary>
    /// Минимальная доля скидки (например, 0.2 = 20%).
    /// </summary>
    [DataField]
    public double MinDiscountFraction = 0.2;

    /// <summary>
    /// Максимальная доля скидки (например, 0.4 = 40%).
    /// </summary>
    [DataField]
    public double MaxDiscountFraction = 0.4;

    /// <summary>
    /// Минимальная базовая стоимость товара для получения скидки (товары за 1 BC/C исключаются).
    /// </summary>
    [DataField]
    public FixedPoint2 MinOriginalCost = 2;

    /// <summary>
    /// Скидка применяется только к товарам, базовая цена которых строго меньше этого значения (при 14 допускается 2..13 включительно).
    /// </summary>
    [DataField]
    public FixedPoint2 MaxOriginalCost = 14;

    /// <summary>
    /// Допустимые валюты для применения случайной скидки.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<CurrencyPrototype>> CurrencyWhitelist = new()
    {
        "Bluecrystal",
        "Crystallite",
    };

    /// <summary>
    /// Оставшееся количество покупок со скидкой для каждого выбранного листинга.
    /// </summary>
    [ViewVariables]
    public Dictionary<ProtoId<ListingPrototype>, int> ActiveDiscounts = new();
}
