using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Fish.Store.Components;
using Content.Server._Fish.Store.Systems;
using Content.Server.Store.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.PowerCell;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.StoreDiscount.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._Fish.Store;

[TestFixture]
public sealed class FishBlueShieldUplinkTests : GameTest
{
    private static readonly EntProtoId BlueShieldUplinkId = "FishUplinkNTERTBlueShield";
    private static readonly EntProtoId ErtUplinkId = "UplinkNTERTAmber";
    private static readonly EntProtoId ErtRedUplinkId = "UplinkNTERTRed";
    private static readonly EntProtoId ErtCburnUplinkId = "ClothingHandsPowerGlovesUplinkNTERTCBURN";
    private static readonly EntProtoId ErtGammaUplinkId = "UplinkNTERTGamma";
    private static readonly EntProtoId ErtEpsilonUplinkId = "UplinkNTERTEpsilon";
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

        EntityUid uplink = default;
        EntityUid buyer = default;
        EntityUid ertUplink = default;
        EntityUid syndieUplink = default;
        var restrictedUplinks = new List<(EntProtoId Id, EntityUid Uplink)>();
        var highTierUplinks = new List<(EntProtoId Id, EntityUid Uplink)>();
        var devices = new List<(EntProtoId Id, EntityUid Device)>();

        await server.WaitPost(() =>
        {
            uplink = SEntMan.SpawnEntity(BlueShieldUplinkId, testMap.GridCoords);
            buyer = SEntMan.SpawnEntity("MobHuman", testMap.GridCoords);
            ertUplink = SEntMan.SpawnEntity(ErtUplinkId, testMap.GridCoords);
            syndieUplink = SEntMan.SpawnEntity(SyndicateUplinkId, testMap.GridCoords);

            foreach (var restrictedUplinkId in new[] { ErtRedUplinkId, ErtCburnUplinkId })
            {
                restrictedUplinks.Add((restrictedUplinkId, SEntMan.SpawnEntity(restrictedUplinkId, testMap.GridCoords)));
            }

            foreach (var highTierUplinkId in new[] { ErtGammaUplinkId, ErtEpsilonUplinkId })
            {
                highTierUplinks.Add((highTierUplinkId, SEntMan.SpawnEntity(highTierUplinkId, testMap.GridCoords)));
            }

            foreach (var deviceId in new EntProtoId[] { "EnergyDomeGeneratorPersonalNT", "ClothingEyesGlassesThermalSec" })
            {
                devices.Add((deviceId, SEntMan.SpawnEntity(deviceId, testMap.GridCoords)));
            }
        });

        await server.WaitAssertion(() =>
        {
            var storeSystem = SEntMan.System<StoreSystem>();

            Assert.That(SEntMan.TryGetComponent<StoreComponent>(uplink, out var store), Is.True);
            Assert.That(SEntMan.TryGetComponent<FishStoreRandomDiscountComponent>(uplink, out var discountComp), Is.True);
            Assert.That(SEntMan.HasComponent<StoreDiscountComponent>(uplink), Is.False);

            // Фиксированное распределение: 1+1+1+1+1+3 = 8 позиций.
            Assert.That(discountComp!.ActiveDiscounts, Has.Count.EqualTo(8));

            var available = storeSystem.GetAvailableListings(uplink, uplink, store!).ToDictionary(x => x.ID);

            // Проверяем обновлённые цены ОСЩ и отсутствие удалённых/дублирующих лотов.
            var allListingIds = SProtoMan.EnumeratePrototypes<ListingPrototype>().Select(x => x.ID).ToHashSet();
            Assert.That(allListingIds, Does.Not.Contain("FishERTUplinkClothingEyesGlassesThermalSecBlueShield"));
            Assert.That(allListingIds, Does.Not.Contain("FishERTUplinkEnergyDomeGeneratorPersonalNTBlueShield"));
            Assert.That(available["FishERTUplinkWeaponSubMachineGunWt550b"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(7)));
            Assert.That(available["FishERTUplinkWeaponSubMachineGunDrozdMk2BlueShield"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(7)));
            Assert.That(available["FishERTUplinkWeaponGunLaserCarbineAutomaticBlueShield"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(11)));
            Assert.That(available["FishERTUplinkAutoMenderBruteFilledBlueShield"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(7)));
            Assert.That(available["FishERTUplinkAutoMenderBurnFilledBlueShield"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(7)));
            Assert.That(available["FishERTUplinkPortableRechargerBlueShield"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(14)));
            Assert.That(available["FishBlueShieldUplinkThermalSec"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(14)));
            Assert.That(available["FishBlueShieldUplinkEnergyDomeGrenade"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(available["FishBlueShieldUplinkEnergyDomePersonalNT"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(15)));
            Assert.That(available["FishERTUplinkPouchMedicalNanotrasen"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(2)));
            Assert.That(available["FishERTUplinkPouchMedicalNanotrasen"].Categories, Does.Contain("NTMedicine"));
            Assert.That(available["FishERTUplinkPortableRechargerBlueShield"].IsCostModified, Is.False);
            Assert.That(available["FishBlueShieldUplinkThermalSec"].IsCostModified, Is.False);
            Assert.That(available["FishBlueShieldUplinkEnergyDomeGrenade"].IsCostModified, Is.False);
            Assert.That(available["FishBlueShieldUplinkEnergyDomePersonalNT"].IsCostModified, Is.False);
            Assert.That(available["FishBlueShieldUplinkHammer"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(available["FishBlueShieldUplinkSword"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(available["FishERTUplinkSpearUranium"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(1)));
            Assert.That(available["FishERTUplinkSpearUranium"].Categories, Does.Contain("FishNTMelee"));
            Assert.That(available["FishERTUplinkTacticalAxe"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(2)));
            Assert.That(available["FishERTUplinkTacticalAxe"].Categories, Does.Contain("FishNTMelee"));
            Assert.That(available.ContainsKey("ERTUplinkClothingEyesGlassesThermalSec"), Is.False);
            Assert.That(available.ContainsKey("ERTUplinkEnergyDomeGrenade"), Is.False);
            Assert.That(available.ContainsKey("ERTUplinkEnergyDomeGeneratorPersonalNT"), Is.False);
            Assert.That(available.ContainsKey("ERTUplinkPortableRecharger"), Is.False);

            // Проверяем распределение по категориям и ограничения скидок.
            var discountedListings = available.Values.Where(x => x.IsCostModified).ToList();
            Assert.That(discountedListings, Has.Count.EqualTo(8));

            Assert.That(discountedListings.Count(x => x.Categories.Contains("FishBlueShieldAutoGun")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("FishBlueShieldLasers")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("NTMedicine")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("NTEngineering")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("NTEquipment")), Is.EqualTo(1));
            Assert.That(discountedListings.Count(x => x.Categories.Contains("NTAmmo")), Is.EqualTo(3));

            foreach (var item in discountedListings)
            {
                Assert.That(discountComp.ActiveDiscounts.ContainsKey(item.ID), Is.True);
                Assert.That(item.Categories, Does.Contain(DiscountedCategory));

                foreach (var (currency, originalAmount) in item.OriginalCost)
                {
                    Assert.That(currency == Bluecrystal || currency == Crystallite, Is.True, $"{item.ID}: unexpected currency {currency}");
                    Assert.That(originalAmount, Is.GreaterThan(FixedPoint2.New(1)), $"{item.ID}: 1-cost items must not be discounted");
                    Assert.That(originalAmount, Is.LessThanOrEqualTo(FixedPoint2.New(13)), $"{item.ID}: cost must be <= 13");

                    var discountedAmount = item.Cost[currency];
                    var discountValue = (originalAmount - discountedAmount).Double();
                    var maxCostReduction = Math.Floor(originalAmount.Double()) - 1;
                    var minAllowedDiscount = Math.Clamp(Math.Ceiling(Math.Round(originalAmount.Double() * 0.2, 6)), 1, maxCostReduction);
                    var maxAllowedDiscount = Math.Clamp(Math.Ceiling(Math.Round(originalAmount.Double() * 0.4, 6)), minAllowedDiscount, maxCostReduction);

                    Assert.That(discountedAmount, Is.GreaterThanOrEqualTo(FixedPoint2.New(1)));
                    Assert.That(discountedAmount, Is.LessThan(originalAmount));
                    Assert.That(discountedAmount.Double(), Is.EqualTo(Math.Floor(discountedAmount.Double())));
                    Assert.That(discountValue, Is.GreaterThanOrEqualTo(minAllowedDiscount), $"{item.ID}: discount below ceil(20%)");
                    Assert.That(discountValue, Is.LessThanOrEqualTo(maxAllowedDiscount), $"{item.ID}: discount exceeded ceil(40%)");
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
            Assert.That(discountComp.ActiveDiscounts, Has.Count.EqualTo(7));

            // Проверяем, что на обычном ERT-аплинке и аплинке предателей этой системы скидок нет.
            Assert.That(SEntMan.HasComponent<FishStoreRandomDiscountComponent>(ertUplink), Is.False);
            Assert.That(SEntMan.HasComponent<FishStoreRandomDiscountComponent>(syndieUplink), Is.False);

            var ertStore = SEntMan.GetComponent<StoreComponent>(ertUplink);
            var syndieStore = SEntMan.GetComponent<StoreComponent>(syndieUplink);
            Assert.That(ertStore.FullListingsCatalog.Any(x => x.IsCostModified), Is.False);
            Assert.That(syndieStore.FullListingsCatalog.Any(x => x.IsCostModified), Is.False);

            // Проверяем цены ОБР, ограничение молота/меча по отрядам и общие позиции.
            var ertAvailable = storeSystem.GetAvailableListings(ertUplink, ertUplink, ertStore).ToDictionary(x => x.ID);
            Assert.That(ertAvailable.ContainsKey("FishERTUplinkHammer"), Is.False);
            Assert.That(ertAvailable.ContainsKey("FishERTUplinkSword"), Is.False);
            Assert.That(ertAvailable["FishERTUplinkSpearUranium"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(1)));
            Assert.That(ertAvailable["FishERTUplinkSpearUranium"].Categories, Does.Contain("FishNTMelee"));
            Assert.That(ertAvailable["FishERTUplinkTacticalAxe"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(2)));
            Assert.That(ertAvailable["FishERTUplinkTacticalAxe"].Categories, Does.Contain("FishNTMelee"));
            Assert.That(ertAvailable["FishERTUplinkPouchMedicalNanotrasen"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(2)));
            Assert.That(ertAvailable["FishERTUplinkPouchMedicalNanotrasen"].Categories, Does.Contain("NTMedicine"));
            Assert.That(ertAvailable["ERTUplinkClothingEyesGlassesThermalSec"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(14)));
            Assert.That(ertAvailable["ERTUplinkEnergyDomeGrenade"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(10)));

            foreach (var (restrictedUplinkId, restrictedUplink) in restrictedUplinks)
            {
                var restrictedStore = SEntMan.GetComponent<StoreComponent>(restrictedUplink);
                var restrictedAvailable = storeSystem.GetAvailableListings(restrictedUplink, restrictedUplink, restrictedStore).ToDictionary(x => x.ID);
                Assert.That(restrictedAvailable.ContainsKey("FishERTUplinkHammer"), Is.False, $"{restrictedUplinkId} must not offer FishERTUplinkHammer");
                Assert.That(restrictedAvailable.ContainsKey("FishERTUplinkSword"), Is.False, $"{restrictedUplinkId} must not offer FishERTUplinkSword");
            }

            foreach (var (highTierUplinkId, highTierUplink) in highTierUplinks)
            {
                var highTierStore = SEntMan.GetComponent<StoreComponent>(highTierUplink);
                var highTierAvailable = storeSystem.GetAvailableListings(highTierUplink, highTierUplink, highTierStore).ToDictionary(x => x.ID);
                Assert.That(highTierAvailable["FishERTUplinkHammer"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(25)));
                Assert.That(highTierAvailable["FishERTUplinkSword"].OriginalCost[Bluecrystal], Is.EqualTo(FixedPoint2.New(25)));
                Assert.That(highTierAvailable["ERTUplinkEnergyDomeGeneratorPersonalNT"].OriginalCost[Crystallite], Is.EqualTo(FixedPoint2.New(15)));
            }

            // Проверяем, что в щитах и термалах СБ установлена батарейка PowerCellHigh.
            var powerCellSys = SEntMan.System<PowerCellSystem>();
            foreach (var (deviceId, device) in devices)
            {
                Assert.That(powerCellSys.TryGetBatteryFromSlot(device, out var battery), Is.True, $"{deviceId} missing battery");
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(battery!.Value).EntityPrototype?.ID, Is.EqualTo("PowerCellHigh"));
            }

            // Для позиции за 2 БК округление вверх делает цену 1 БК и корректирует отображаемую скидку до 50%.
            Assert.That(FishStoreRandomDiscountSystem.TryGetDiscountBounds(FixedPoint2.New(1), discountComp, out _, out _), Is.False);
            Assert.That(FishStoreRandomDiscountSystem.TryGetDiscountBounds(FixedPoint2.New(2), discountComp, out var min2, out var max2), Is.True);
            Assert.That(min2, Is.EqualTo(1));
            Assert.That(max2, Is.EqualTo(1));

            var listing2 = new ListingDataWithCostModifiers(new ListingData
            {
                OriginalCost = new Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2>
                {
                    [Bluecrystal] = FixedPoint2.New(2),
                },
            });
            listing2.AddCostModifier("Test", new Dictionary<ProtoId<CurrencyPrototype>, FixedPoint2>
            {
                [Bluecrystal] = FixedPoint2.New(-min2),
            });
            Assert.That(listing2.Cost[Bluecrystal], Is.EqualTo(FixedPoint2.New(1)));
            Assert.That(listing2.GetModifiersSummaryRelative()[Bluecrystal], Is.EqualTo(-0.5f));
        });
    }
}
