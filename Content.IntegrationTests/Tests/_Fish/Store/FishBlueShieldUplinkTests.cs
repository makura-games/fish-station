using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Fish.Store.Components;
using Content.Server.Store.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.StoreDiscount.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._Fish.Store;

[TestFixture]
public sealed class FishBlueShieldUplinkTests : GameTest
{
    private static readonly EntProtoId BlueShieldUplinkId = "FishUplinkNTERTBlueShield";
    private static readonly EntProtoId ErtUplinkId = "UplinkNTERTAmber";
    private static readonly EntProtoId SyndicateUplinkId = "BaseUplinkRadio20TC";
    private static readonly ProtoId<StoreCategoryPrototype> DiscountedCategory = "DiscountedItems";
    private static readonly ProtoId<CurrencyPrototype> Bluecrystal = "Bluecrystal";
    private static readonly ProtoId<CurrencyPrototype> Crystallite = "Crystallite";

    [Test]
    public async Task BlueShieldPricesAndExclusiveDiscountsWork()
    {
        var pair = Pair;
        var server = pair.Server;

        var testMap = await pair.CreateTestMap();
        await server.WaitIdleAsync();

        server.ResolveDependency<IRobustRandom>().SetSeed(42);

        await server.WaitAssertion(() =>
        {
            var storeSystem = SEntMan.System<StoreSystem>();
            var uplink = SEntMan.SpawnEntity(BlueShieldUplinkId, testMap.GridCoords);
            var buyer = SEntMan.SpawnEntity("MobHuman", testMap.GridCoords);

            Assert.That(SEntMan.TryGetComponent<StoreComponent>(uplink, out var store), Is.True);
            Assert.That(SEntMan.TryGetComponent<FishStoreRandomDiscountComponent>(uplink, out var discountComp), Is.True);
            Assert.That(SEntMan.HasComponent<StoreDiscountComponent>(uplink), Is.False);

            // Фиксированное распределение: 1+1+1+1+1+2 = 7 позиций.
            Assert.That(discountComp!.ActiveDiscounts, Has.Count.EqualTo(7));

            var available = storeSystem.GetAvailableListings(uplink, uplink, store!).ToDictionary(x => x.ID);

            // Проверяем обновлённые цены ОСЩ и отсутствие удалённых/дублирующих лотов.
            var allListingIds = SProtoMan.EnumeratePrototypes<ListingPrototype>().Select(x => x.ID).ToHashSet();
            Assert.That(allListingIds, Does.Not.Contain("FishERTUplinkClothingEyesGlassesThermalSecBlueShield"));
            Assert.That(allListingIds, Does.Not.Contain("FishERTUplinkEnergyDomeGeneratorPersonalNTBlueShield"));
            Assert.That(available["FishERTUplinkWeaponSubMachineGunWt550b"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(7)));
            Assert.That(available["FishERTUplinkWeaponSubMachineGunDrozdMk2BlueShield"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(7)));
            Assert.That(available["FishERTUplinkWeaponGunLaserCarbineAutomaticBlueShield"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(11)));
            Assert.That(available["FishERTUplinkAutoMenderBruteFilledBlueShield"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(6)));
            Assert.That(available["FishERTUplinkAutoMenderBurnFilledBlueShield"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(6)));
            Assert.That(available["FishERTUplinkPortableRechargerBlueShield"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(14)));
            Assert.That(available["FishBlueShieldUplinkThermalSec"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(16)));
            Assert.That(available["FishBlueShieldUplinkEnergyDomeBackpackNT"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(16)));
            Assert.That(available["FishBlueShieldUplinkHammer"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(available["FishBlueShieldUplinkSword"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(available.ContainsKey("ERTUplinkClothingEyesGlassesThermalSec"), Is.False);
            Assert.That(available.ContainsKey("ERTUplinkEnergyDomeGeneratorBackpackNT"), Is.False);
            Assert.That(available.ContainsKey("ERTUplinkPortableRecharger"), Is.False);

            // Проверяем распределение по категориям и ограничения скидок.
            var discountedListings = available.Values.Where(x => x.IsCostModified).ToList();
            Assert.That(discountedListings, Has.Count.EqualTo(7));

            Assert.That(discountedListings.Count(x => x.Categories.Contains("FishBlueShieldAutoGun")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("FishBlueShieldLasers")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("NTMedicine")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("NTEngineering")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("NTEquipment")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("NTAmmo")), Is.EqualTo(2));

            foreach (var item in discountedListings)
            {
                Assert.That(discountComp.ActiveDiscounts.ContainsKey(item.ID), Is.True);
                Assert.That(item.Categories, Does.Contain(DiscountedCategory));

                foreach (var (currency, originalAmount) in item.OriginalCost)
                {
                    Assert.That(currency == Bluecrystal || currency == Crystallite, Is.True, $"{item.ID}: unexpected currency {currency}");
                    Assert.That(originalAmount, Is.GreaterThan(FixedPoint2.New(1)), $"{item.ID}: 1-cost items must not be discounted");
                    Assert.That(originalAmount, Is.LessThan(FixedPoint2.New(15)), $"{item.ID}: cost must be < 15");

                    var discountedAmount = item.Cost[currency];
                    var discountValue = (originalAmount - discountedAmount).Double();
                    var maxAllowedDiscount = Math.Floor(Math.Round(originalAmount.Double() * 0.4, 6));

                    Assert.That(discountedAmount, Is.GreaterThanOrEqualTo(FixedPoint2.New(1)));
                    Assert.That(discountedAmount, Is.LessThan(originalAmount));
                    Assert.That(discountedAmount.Double(), Is.EqualTo(Math.Floor(discountedAmount.Double())));
                    Assert.That(discountValue, Is.LessThanOrEqualTo(maxAllowedDiscount), $"{item.ID}: discount exceeded floor(40%)");
                }
            }

            // Покупаем одну скидочную позицию и проверяем списание со скидкой и сброс цены.
            var target = discountedListings[0];
            var targetCurrency = target.Cost.Keys.First();
            var initialBalance = store!.Balance[targetCurrency];
            var discountedPrice = target.Cost[targetCurrency];
            var originalPrice = target.OriginalCost[targetCurrency];

            var buyMsg = new StoreBuyListingMessage(target.ID, null) { Actor = buyer };
            SEntMan.EventBus.RaiseLocalEvent(uplink, buyMsg);

            Assert.That(store.Balance[targetCurrency], Is.EqualTo(initialBalance - discountedPrice));
            Assert.That(target.IsCostModified, Is.False);
            Assert.That(target.Cost[targetCurrency], Is.EqualTo(originalPrice));
            Assert.That(target.Categories, Does.Not.Contain(DiscountedCategory));
            Assert.That(discountComp.ActiveDiscounts, Has.Count.EqualTo(6));

            // Проверяем, что на обычном ERT-аплинке и аплинке предателей этой системы скидок нет.
            var ertUplink = SEntMan.SpawnEntity(ErtUplinkId, testMap.GridCoords);
            var syndieUplink = SEntMan.SpawnEntity(SyndicateUplinkId, testMap.GridCoords);

            Assert.That(SEntMan.HasComponent<FishStoreRandomDiscountComponent>(ertUplink), Is.False);
            Assert.That(SEntMan.HasComponent<FishStoreRandomDiscountComponent>(syndieUplink), Is.False);

            var ertStore = SEntMan.GetComponent<StoreComponent>(ertUplink);
            var syndieStore = SEntMan.GetComponent<StoreComponent>(syndieUplink);
            Assert.That(ertStore.FullListingsCatalog.Any(x => x.IsCostModified), Is.False);
            Assert.That(syndieStore.FullListingsCatalog.Any(x => x.IsCostModified), Is.False);

            // У обычного ОБР цены на термалы и Бастион остаются 10 C.
            var ertAvailable = storeSystem.GetAvailableListings(ertUplink, ertUplink, ertStore).ToDictionary(x => x.ID);
            Assert.That(ertAvailable["ERTUplinkClothingEyesGlassesThermalSec"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(ertAvailable["ERTUplinkEnergyDomeGeneratorBackpackNT"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(10)));
        });
    }
}
