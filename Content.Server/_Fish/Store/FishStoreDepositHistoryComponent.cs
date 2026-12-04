using Content.Shared.FixedPoint;
using Content.Shared.Store;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.Store;

/// <summary>
/// Запись о внесённых в магазин физических предметах валюты для точного возврата при выводе.
/// </summary>
[DataDefinition]
public partial struct FishDepositedCurrencyEntry
{
    /// <summary>
    /// Прототип сущности, которую нужно выдать при выводе этой записи.
    /// </summary>
    [DataField]
    public EntProtoId ProtoId;

    /// <summary>
    /// Количество оставшихся единиц данного прототипа в истории депозитов.
    /// </summary>
    [DataField]
    public int Count;

    /// <summary>
    /// Номинал одной единицы предмета в соответствующей валюте магазина.
    /// </summary>
    [DataField]
    public FixedPoint2 ValuePerUnit;
}

/// <summary>
/// Хранит историю внесённой физической валюты магазина, чтобы вывод возвращал исходные предметы (например, монеты).
/// </summary>
[RegisterComponent]
public sealed partial class FishStoreDepositHistoryComponent : Component
{
    /// <summary>
    /// История внесённых предметов по типу валюты.
    /// Записи упорядочены от старых к новым: покупка списывает с начала (FIFO), вывод возвращает с конца (LIFO).
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<CurrencyPrototype>, List<FishDepositedCurrencyEntry>> Deposits = new();
}
