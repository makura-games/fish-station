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
    [DataField]
    public EntProtoId ProtoId;

    [DataField]
    public int Count;

    [DataField]
    public FixedPoint2 ValuePerUnit;
}

/// <summary>
/// Хранит историю внесённой физической валюты магазина, чтобы вывод возвращал исходные предметы (например, монеты).
/// </summary>
[RegisterComponent]
public sealed partial class FishStoreDepositHistoryComponent : Component
{
    [DataField]
    public Dictionary<ProtoId<CurrencyPrototype>, List<FishDepositedCurrencyEntry>> Deposits = new();
}
