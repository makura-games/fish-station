using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Cargo.Systems;
using Content.Server.Hands.Systems;
using Content.Server.Stack;
using Content.Server.Store.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Stacks;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Fish.Store;

[TestFixture]
public sealed class FishTreasureCoinStoreTest : GameTest
{
    private static readonly (string ProtoId, double UnitPrice)[] Coins =
    [
        ("TreasureCoinIron", 75),
        ("TreasureCoinSilver", 125),
        ("TreasureCoinGold", 175),
        ("TreasureCoinAdamantine", 250),
        ("TreasureCoinDiamond", 500),
    ];

    [Test]
    public async Task TreasureCoinsStackOnlyWithSameTypeAndScalePrice()
    {
        var pair = Pair;
        var server = pair.Server;

        var testMap = await pair.CreateTestMap();
        await server.WaitIdleAsync();

        var stackSys = server.System<StackSystem>();
        var pricingSys = server.System<PricingSystem>();

        await server.WaitAssertion(() =>
        {
            var coords = testMap.GridCoords;

            foreach (var (protoId, unitPrice) in Coins)
            {
                var first = SEntMan.SpawnEntity(protoId, coords);
                var second = SEntMan.SpawnEntity(protoId, coords);

                Assert.That(SEntMan.TryGetComponent(first, out StackComponent? firstStack), Is.True, $"{protoId} must have StackComponent");
                Assert.That(stackSys.GetMaxCount(firstStack!), Is.EqualTo(int.MaxValue), $"{protoId} stack limit should be int.MaxValue");

                var merged = stackSys.TryMergeStacks(second, first, out var transferred);
                Assert.That(merged, Is.True, $"{protoId} should merge with itself");
                Assert.That(transferred, Is.EqualTo(1));
                Assert.That(firstStack!.Count, Is.EqualTo(2));
                Assert.That(pricingSys.GetPrice(first), Is.EqualTo(unitPrice * 2));
            }

            var gold = SEntMan.SpawnEntity("TreasureCoinGold", coords);
            var silver = SEntMan.SpawnEntity("TreasureCoinSilver", coords);
            Assert.That(stackSys.TryMergeStacks(gold, silver, out _), Is.False, "Different coin types must not stack together");

            var d2 = SEntMan.SpawnEntity("d2Dice", coords);
            Assert.That(SEntMan.HasComponent<CurrencyComponent>(d2), Is.False, "d2Dice must not become store currency");

            var datadisk = SEntMan.SpawnEntity("TreasureDatadiskEncrypted", coords);
            Assert.That(SEntMan.HasComponent<StackComponent>(datadisk), Is.False);
            Assert.That(pricingSys.GetPrice(datadisk), Is.EqualTo(500));

            var cpu = SEntMan.SpawnEntity("TreasureCPUSupercharged", coords);
            Assert.That(SEntMan.HasComponent<StackComponent>(cpu), Is.False);
            Assert.That(pricingSys.GetPrice(cpu), Is.EqualTo(750));
        });
    }

    [Test]
    public async Task BlackMarketWithdrawReturnsExactDepositedCoins()
    {
        var pair = Pair;
        var server = pair.Server;

        var testMap = await pair.CreateTestMap();
        await server.WaitIdleAsync();

        var stackSys = server.System<StackSystem>();
        var storeSys = server.System<StoreSystem>();
        var handsSys = server.System<HandsSystem>();

        await server.WaitAssertion(() =>
        {
            var coords = testMap.GridCoords;
            var buyer = SEntMan.SpawnEntity("MobHuman", coords);
            var console = SEntMan.SpawnEntity("ComputerPirateUplink", coords);

            Assert.That(SEntMan.TryGetComponent(console, out StoreComponent? store), Is.True);

            var goldStack = SEntMan.SpawnEntity("TreasureCoinGold", coords);
            stackSys.SetCount((goldStack, null), 3);

            var silverStack = SEntMan.SpawnEntity("TreasureCoinSilver", coords);
            stackSys.SetCount((silverStack, null), 2);

            Assert.That(storeSys.TryAddCurrency((goldStack, null), (console, store!)), Is.True);
            Assert.That(storeSys.TryAddCurrency((silverStack, null), (console, store)), Is.True);
            Assert.That(store.Balance["Doubloon"], Is.EqualTo(FixedPoint2.New(5)));

            // Выводим 2 — должны вернуться именно 2 серебряные монеты (последний депозит), а не Doubloon1.
            SEntMan.EventBus.RaiseLocalEvent(console, new StoreRequestWithdrawMessage("Doubloon", 2) { Actor = buyer });

            var withdrawnSilver = handsSys.EnumerateHeld(buyer).FirstOrDefault();
            Assert.That(withdrawnSilver, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(withdrawnSilver).EntityPrototype?.ID, Is.EqualTo("TreasureCoinSilver"));
            Assert.That(stackSys.GetCount(withdrawnSilver), Is.EqualTo(2));
            handsSys.TryDrop(buyer, withdrawnSilver);

            // Выводим оставшиеся 3 — должны вернуться именно 3 золотые монеты.
            SEntMan.EventBus.RaiseLocalEvent(console, new StoreRequestWithdrawMessage("Doubloon", 3) { Actor = buyer });

            var withdrawnGold = handsSys.EnumerateHeld(buyer).FirstOrDefault();
            Assert.That(withdrawnGold, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(withdrawnGold).EntityPrototype?.ID, Is.EqualTo("TreasureCoinGold"));
            Assert.That(stackSys.GetCount(withdrawnGold), Is.EqualTo(3));
            Assert.That(store.Balance["Doubloon"], Is.EqualTo(FixedPoint2.Zero));
            handsSys.TryDrop(buyer, withdrawnGold);

            // Проверяем покупку и последующий вывод остатка: 2 железные монеты + 2 дублона -> покупка за 1..2 ДБ -> вывод остатка.
            var ironStack = SEntMan.SpawnEntity("TreasureCoinIron", coords);
            stackSys.SetCount((ironStack, null), 2);
            var doubloonStack = SEntMan.SpawnEntity("Doubloon1", coords);
            stackSys.SetCount((doubloonStack, null), 2);

            Assert.That(storeSys.TryAddCurrency((ironStack, null), (console, store)), Is.True);
            Assert.That(storeSys.TryAddCurrency((doubloonStack, null), (console, store)), Is.True);
            Assert.That(store.Balance["Doubloon"], Is.EqualTo(FixedPoint2.New(4)));

            var cheapListing = store.FullListingsCatalog.First(x =>
                x.Cost.TryGetValue("Doubloon", out var cost) &&
                cost >= FixedPoint2.New(1) &&
                cost <= FixedPoint2.New(2) &&
                (x.Conditions == null || x.Conditions.Count == 0));

            var listingCost = cheapListing.Cost["Doubloon"].Int();
            SEntMan.EventBus.RaiseLocalEvent(console, new StoreBuyListingMessage(cheapListing.ID, null) { Actor = buyer });

            var remaining = 4 - listingCost;
            Assert.That(store.Balance["Doubloon"], Is.EqualTo(FixedPoint2.New(remaining)));

            foreach (var held in handsSys.EnumerateHeld(buyer).ToArray())
            {
                handsSys.TryDrop(buyer, held);
            }

            // Удалим возможные дублоны под ногами на карте, чтобы проверить только свежий вывод.
            var beforeEntities = GetCurrencyEntities();

            SEntMan.EventBus.RaiseLocalEvent(console, new StoreRequestWithdrawMessage("Doubloon", remaining) { Actor = buyer });

            var newlySpawnedCurrencies = GetCurrencyEntities()
                .Where(uid => !beforeEntities.Contains(uid))
                .ToList();

            var totalWithdrawn = newlySpawnedCurrencies.Sum(uid => stackSys.GetCount(uid));
            Assert.That(totalWithdrawn, Is.EqualTo(remaining));
            Assert.That(store.Balance["Doubloon"], Is.EqualTo(FixedPoint2.Zero));
        });
    }

    private HashSet<EntityUid> GetCurrencyEntities()
    {
        var result = new HashSet<EntityUid>();
        var query = SEntMan.EntityQueryEnumerator<CurrencyComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            result.Add(uid);
        }

        return result;
    }
}
