using Content.Server._Fish.Store.Components;
using Content.Server.Store.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Fish.Store.Systems;

/// <summary>
/// Применяет случайные процентные скидки с фиксированным распределением по категориям
/// при инициализации аплинка Синего Щита.
/// </summary>
public sealed partial class FishStoreRandomDiscountSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StoreSystem _store = default!;
    [Dependency] private EntityQuery<StoreComponent> _storeQuery = default!;

    private const string DiscountModifierSourceId = "FishBlueShieldRandomDiscount";
    private static readonly ProtoId<StoreCategoryPrototype> DiscountedStoreCategory = "DiscountedItems";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FishStoreRandomDiscountComponent, MapInitEvent>(OnMapInit, after: [typeof(StoreSystem)]);
        SubscribeLocalEvent<StoreBuyFinishedEvent>(OnBuyFinished);
    }

    private void OnMapInit(Entity<FishStoreRandomDiscountComponent> ent, ref MapInitEvent args)
    {
        if (!_storeQuery.TryComp(ent, out var store))
            return;

        if (ent.Comp.CategoryDiscounts.Count == 0)
            return;

        var eligibleByCategory = new Dictionary<ProtoId<StoreCategoryPrototype>, List<ListingDataWithCostModifiers>>();
        foreach (var category in ent.Comp.CategoryDiscounts.Keys)
        {
            eligibleByCategory[category] = new List<ListingDataWithCostModifiers>();
        }

        foreach (var listing in _store.GetAvailableListings(ent, ent, store))
        {
            if (!IsEligibleForDiscount(listing, ent.Comp))
                continue;

            foreach (var category in listing.Categories)
            {
                if (eligibleByCategory.TryGetValue(category, out var categoryListings))
                    categoryListings.Add(listing);
            }
        }

        var chosenListingIds = new HashSet<string>();
        foreach (var (category, targetCount) in ent.Comp.CategoryDiscounts)
        {
            if (targetCount <= 0 || !eligibleByCategory.TryGetValue(category, out var candidates))
                continue;

            // Исключаем позиции, уже выбранные в других категориях (если у листинга несколько категорий).
            var availableCandidates = new List<ListingDataWithCostModifiers>(candidates.Count);
            foreach (var candidate in candidates)
            {
                if (!chosenListingIds.Contains(candidate.ID))
                    availableCandidates.Add(candidate);
            }

            if (availableCandidates.Count == 0)
                continue;

            var count = Math.Min(targetCount, availableCandidates.Count);
            var chosen = _random.GetItems(availableCandidates, count, allowDuplicates: false);

            foreach (var listing in chosen)
            {
                var modifiers = BuildDiscountModifiers(listing, ent.Comp);
                if (modifiers.Count == 0)
                    continue;

                listing.AddCostModifier(DiscountModifierSourceId, modifiers);
                listing.Categories.Add(DiscountedStoreCategory);
                ent.Comp.ActiveDiscounts[listing.ID] = 1;
                chosenListingIds.Add(listing.ID);
            }
        }
    }

    private void OnBuyFinished(ref StoreBuyFinishedEvent ev)
    {
        if (!TryComp<FishStoreRandomDiscountComponent>(ev.StoreUid, out var discountComp))
            return;

        var purchased = ev.PurchasedItem;
        if (!discountComp.ActiveDiscounts.TryGetValue(purchased.ID, out var remaining) || remaining <= 0)
            return;

        remaining--;
        if (remaining > 0)
        {
            discountComp.ActiveDiscounts[purchased.ID] = remaining;
            return;
        }

        discountComp.ActiveDiscounts.Remove(purchased.ID);
        purchased.RemoveCostModifier(DiscountModifierSourceId);
        purchased.Categories.Remove(DiscountedStoreCategory);
    }

    private static bool IsEligibleForDiscount(ListingDataWithCostModifiers listing, FishStoreRandomDiscountComponent comp)
    {
        if (listing.IsCostModified || listing.OriginalCost.Count == 0)
            return false;

        foreach (var (currency, amount) in listing.OriginalCost)
        {
            if (!comp.CurrencyWhitelist.Contains(currency))
                return false;

            if (amount < comp.MinOriginalCost || amount >= comp.MaxOriginalCost)
                return false;

            if (!TryGetDiscountBounds(amount, comp, out _, out _))
                return false;
        }

        return true;
    }

    private Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2> BuildDiscountModifiers(
        ListingDataWithCostModifiers listing,
        FishStoreRandomDiscountComponent comp)
    {
        var modifiers = new Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2>(listing.OriginalCost.Count);
        foreach (var (currency, amount) in listing.OriginalCost)
        {
            if (!TryGetDiscountBounds(amount, comp, out var minDiscount, out var maxDiscount))
                continue;

            var discountAmount = _random.Next(minDiscount, maxDiscount + 1);
            modifiers[currency] = -discountAmount;
        }

        return modifiers;
    }

    internal static bool TryGetDiscountBounds(
        FixedPoint2 originalCost,
        FishStoreRandomDiscountComponent comp,
        out int minDiscount,
        out int maxDiscount)
    {
        var costDouble = originalCost.Double();
        var maxAllowedDiscount = (int) Math.Floor(costDouble) - 1;
        if (maxAllowedDiscount < 1)
        {
            minDiscount = 0;
            maxDiscount = 0;
            return false;
        }

        // Скидку округляем вверх и ограничиваем границы так, чтобы цена оставалась не ниже 1 кристалла.
        minDiscount = Math.Clamp((int) Math.Ceiling(Math.Round(costDouble * comp.MinDiscountFraction, 6)), 1, maxAllowedDiscount);
        maxDiscount = Math.Clamp((int) Math.Ceiling(Math.Round(costDouble * comp.MaxDiscountFraction, 6)), minDiscount, maxAllowedDiscount);

        return maxDiscount >= minDiscount;
    }
}
