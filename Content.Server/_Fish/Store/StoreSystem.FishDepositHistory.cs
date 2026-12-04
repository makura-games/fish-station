using Content.Server._Fish.Store;
using Content.Shared.FixedPoint;
using Content.Shared.Stacks;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Store.Systems;

public sealed partial class StoreSystem
{
    [Dependency] private EntityQuery<FishStoreDepositHistoryComponent> _depositHistoryQuery = default!;

    /// <summary>
    /// Сохраняет прототип и количество реально внесённых в магазин предметов валюты для последующего точного вывода.
    /// </summary>
    protected override void OnCurrencyDeposited(
        EntityUid storeUid,
        StoreComponent store,
        EntityUid currencyUid,
        CurrencyComponent currency,
        StackComponent? stack)
    {
        if (currency.Price.Count != 1)
            return;

        using var enumerator = currency.Price.GetEnumerator();
        if (!enumerator.MoveNext())
            return;

        var (currencyId, valuePerUnit) = enumerator.Current;
        if (valuePerUnit <= FixedPoint2.Zero)
            return;

        var count = stack?.Count ?? 1;
        if (count <= 0)
            return;

        EntProtoId protoId;
        if (stack != null && ProtoMan.Resolve(stack.StackTypeId, out var stackProto))
        {
            protoId = stackProto.Spawn;
        }
        else if (MetaData(currencyUid).EntityPrototype is { } entityProto)
        {
            protoId = entityProto.ID;
        }
        else
        {
            return;
        }

        var history = EnsureComp<FishStoreDepositHistoryComponent>(storeUid);
        if (!history.Deposits.TryGetValue(currencyId, out var entries))
        {
            entries = new List<FishDepositedCurrencyEntry>();
            history.Deposits[currencyId] = entries;
        }

        if (entries.Count > 0 &&
            entries[^1].ProtoId == protoId &&
            entries[^1].ValuePerUnit == valuePerUnit)
        {
            var last = entries[^1];
            last.Count += count;
            entries[^1] = last;
            return;
        }

        entries.Add(new FishDepositedCurrencyEntry
        {
            ProtoId = protoId,
            Count = count,
            ValuePerUnit = valuePerUnit,
        });
    }

    /// <summary>
    /// Списывает внесённые единицы валюты из истории (FIFO), когда баланс магазина стал меньше суммы отслеживаемых депозитов.
    /// </summary>
    private void ConsumeDepositedCurrencyOnSpend(
        EntityUid storeUid,
        StoreComponent store,
        ProtoId<CurrencyPrototype> currency)
    {
        if (!_depositHistoryQuery.TryComp(storeUid, out var history) ||
            !history.Deposits.TryGetValue(currency, out var entries) ||
            entries.Count == 0)
        {
            return;
        }

        var trackedTotal = FixedPoint2.Zero;
        foreach (var entry in entries)
        {
            if (entry.Count > 0 && entry.ValuePerUnit > FixedPoint2.Zero)
                trackedTotal += entry.ValuePerUnit * entry.Count;
        }

        var newBalance = store.Balance.GetValueOrDefault(currency);
        var excess = trackedTotal - newBalance;

        while (excess > FixedPoint2.Zero && entries.Count > 0)
        {
            var entry = entries[0];
            if (entry.Count <= 0 || entry.ValuePerUnit <= FixedPoint2.Zero)
            {
                entries.RemoveAt(0);
                continue;
            }

            var unitsToConsume = Math.Min(
                entry.Count,
                (int) MathF.Ceiling((float) (excess / entry.ValuePerUnit)));

            if (unitsToConsume <= 0)
                break;

            excess -= entry.ValuePerUnit * unitsToConsume;
            entry.Count -= unitsToConsume;

            if (entry.Count <= 0)
                entries.RemoveAt(0);
            else
                entries[0] = entry;
        }
    }

    /// <summary>
    /// Выводит ранее внесённые физические предметы валюты (в обратном порядке внесения — LIFO),
    /// возвращая остаток суммы, который нужно доспавнить стандартной валютой из прототипа.
    /// </summary>
    private FixedPoint2 WithdrawDepositedCurrency(
        EntityUid storeUid,
        EntityUid buyer,
        ProtoId<CurrencyPrototype> currency,
        FixedPoint2 amountRemaining,
        EntityCoordinates coordinates)
    {
        if (amountRemaining <= FixedPoint2.Zero)
            return amountRemaining;

        if (!_depositHistoryQuery.TryComp(storeUid, out var history) ||
            !history.Deposits.TryGetValue(currency, out var entries) ||
            entries.Count == 0)
        {
            return amountRemaining;
        }

        for (var i = entries.Count - 1; i >= 0 && amountRemaining > FixedPoint2.Zero; i--)
        {
            var entry = entries[i];
            if (entry.Count <= 0 || entry.ValuePerUnit <= FixedPoint2.Zero)
            {
                entries.RemoveAt(i);
                continue;
            }

            var maxUnits = (int) MathF.Floor((float) (amountRemaining / entry.ValuePerUnit));
            var unitsToWithdraw = Math.Min(entry.Count, maxUnits);
            if (unitsToWithdraw <= 0)
                continue;

            var ents = _stack.SpawnMultipleAtPosition(entry.ProtoId, unitsToWithdraw, coordinates);
            foreach (var ent in ents)
            {
                _hands.PickupOrDrop(buyer, ent);
            }

            amountRemaining -= entry.ValuePerUnit * unitsToWithdraw;
            entry.Count -= unitsToWithdraw;

            if (entry.Count <= 0)
                entries.RemoveAt(i);
            else
                entries[i] = entry;
        }

        return amountRemaining;
    }
}
