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
    private const string DeterministicTestListingId = "UplinkPiratePickaxe";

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

        var coinResults = new List<(string ProtoId, double UnitPrice, EntityUid FirstUid, bool Merged, int Transferred)>();
        var crossTypeMerged = true;
        EntityUid d2 = default;
        EntityUid datadisk = default;
        EntityUid cpu = default;

        await server.WaitPost(() =>
        {
            var coords = testMap.GridCoords;

            foreach (var (protoId, unitPrice) in Coins)
            {
                var first = SEntMan.SpawnEntity(protoId, coords);
                var second = SEntMan.SpawnEntity(protoId, coords);
                var merged = stackSys.TryMergeStacks(second, first, out var transferred);
                coinResults.Add((protoId, unitPrice, first, merged, transferred));
            }

            var gold = SEntMan.SpawnEntity("TreasureCoinGold", coords);
            var silver = SEntMan.SpawnEntity("TreasureCoinSilver", coords);
            crossTypeMerged = stackSys.TryMergeStacks(gold, silver, out _);

            d2 = SEntMan.SpawnEntity("d2Dice", coords);
            datadisk = SEntMan.SpawnEntity("TreasureDatadiskEncrypted", coords);
            cpu = SEntMan.SpawnEntity("TreasureCPUSupercharged", coords);
        });

        await server.WaitAssertion(() =>
        {
            foreach (var (protoId, unitPrice, firstUid, merged, transferred) in coinResults)
            {
                Assert.That(SEntMan.TryGetComponent(firstUid, out StackComponent firstStack), Is.True, $"{protoId} must have StackComponent");
                Assert.That(stackSys.GetMaxCount(firstStack), Is.EqualTo(int.MaxValue), $"{protoId} stack limit should be int.MaxValue");
                Assert.That(merged, Is.True, $"{protoId} should merge with itself");
                Assert.That(transferred, Is.EqualTo(1));
                Assert.That(firstStack.Count, Is.EqualTo(2));
                Assert.That(pricingSys.GetPrice(firstUid), Is.EqualTo(unitPrice * 2));
            }

            Assert.That(crossTypeMerged, Is.False, "Different coin types must not stack together");
            Assert.That(SEntMan.HasComponent<CurrencyComponent>(d2), Is.False, "d2Dice must not become store currency");

            Assert.That(SEntMan.HasComponent<StackComponent>(datadisk), Is.False);
            Assert.That(pricingSys.GetPrice(datadisk), Is.EqualTo(500));

            Assert.That(SEntMan.HasComponent<StackComponent>(cpu), Is.False);
            Assert.That(pricingSys.GetPrice(cpu), Is.EqualTo(750));
        });
    }

    [Test]
    public async Task BlackMarketWithdrawReturnsDepositedCoinsInLifoOrder()
    {
        var pair = Pair;
        var server = pair.Server;

        var testMap = await pair.CreateTestMap();
        await server.WaitIdleAsync();

        var stackSys = server.System<StackSystem>();
        var storeSys = server.System<StoreSystem>();
        var handsSys = server.System<HandsSystem>();

        EntityUid buyer = default;
        EntityUid console = default;
        StoreComponent store = default!;
        var addedGold = false;
        var addedSilver = false;
        FixedPoint2 balanceAfterDeposits = FixedPoint2.Zero;

        await server.WaitPost(() =>
        {
            var coords = testMap.GridCoords;
            buyer = SEntMan.SpawnEntity("MobHuman", coords);
            console = SEntMan.SpawnEntity("ComputerPirateUplink", coords);
            store = SEntMan.GetComponent<StoreComponent>(console);

            var goldStack = SEntMan.SpawnEntity("TreasureCoinGold", coords);
            stackSys.SetCount((goldStack, null), 3);

            var silverStack = SEntMan.SpawnEntity("TreasureCoinSilver", coords);
            stackSys.SetCount((silverStack, null), 2);

            addedGold = storeSys.TryAddCurrency((goldStack, null), (console, store));
            addedSilver = storeSys.TryAddCurrency((silverStack, null), (console, store));
            balanceAfterDeposits = store.Balance.GetValueOrDefault("Doubloon");
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(addedGold, Is.True);
            Assert.That(addedSilver, Is.True);
            Assert.That(balanceAfterDeposits, Is.EqualTo(FixedPoint2.New(5)));
        });

        EntityUid withdrawnSilver = default;
        await server.WaitPost(() =>
        {
            // Выводим 2 — должны вернуться именно 2 серебряные монеты (последний депозит), а не Doubloon1.
            SEntMan.EventBus.RaiseLocalEvent(console, new StoreRequestWithdrawMessage("Doubloon", 2) { Actor = buyer });
            withdrawnSilver = handsSys.EnumerateHeld(buyer).FirstOrDefault();
            if (withdrawnSilver != default)
                handsSys.TryDrop(buyer, withdrawnSilver);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(withdrawnSilver, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(withdrawnSilver).EntityPrototype?.ID, Is.EqualTo("TreasureCoinSilver"));
            Assert.That(stackSys.GetCount(withdrawnSilver), Is.EqualTo(2));
        });

        EntityUid withdrawnGold = default;
        FixedPoint2 balanceAfterAllWithdraws = FixedPoint2.New(-1);
        await server.WaitPost(() =>
        {
            // Выводим оставшиеся 3 — должны вернуться именно 3 золотые монеты.
            SEntMan.EventBus.RaiseLocalEvent(console, new StoreRequestWithdrawMessage("Doubloon", 3) { Actor = buyer });
            withdrawnGold = handsSys.EnumerateHeld(buyer).FirstOrDefault();
            balanceAfterAllWithdraws = store.Balance.GetValueOrDefault("Doubloon");
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(withdrawnGold, Is.Not.EqualTo(default(EntityUid)));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(withdrawnGold).EntityPrototype?.ID, Is.EqualTo("TreasureCoinGold"));
            Assert.That(stackSys.GetCount(withdrawnGold), Is.EqualTo(3));
            Assert.That(balanceAfterAllWithdraws, Is.EqualTo(FixedPoint2.Zero));
        });
    }

    [Test]
    public async Task BlackMarketSpendConsumesDepositsFifoAndWithdrawsRemainder()
    {
        var pair = Pair;
        var server = pair.Server;

        var testMap = await pair.CreateTestMap();
        await server.WaitIdleAsync();

        var stackSys = server.System<StackSystem>();
        var storeSys = server.System<StoreSystem>();
        var handsSys = server.System<HandsSystem>();

        var addedIron = false;
        var addedDoubloon = false;
        var listingFound = false;
        FixedPoint2 balanceAfterBuy = FixedPoint2.Zero;
        FixedPoint2 balanceAfterWithdraw = FixedPoint2.New(-1);
        var newlySpawnedCurrencies = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            var coords = testMap.GridCoords;
            var buyer = SEntMan.SpawnEntity("MobHuman", coords);
            var console = SEntMan.SpawnEntity("ComputerPirateUplink", coords);
            var store = SEntMan.GetComponent<StoreComponent>(console);

            var ironStack = SEntMan.SpawnEntity("TreasureCoinIron", coords);
            stackSys.SetCount((ironStack, null), 2);

            var doubloonStack = SEntMan.SpawnEntity("Doubloon1", coords);
            stackSys.SetCount((doubloonStack, null), 2);

            addedIron = storeSys.TryAddCurrency((ironStack, null), (console, store));
            addedDoubloon = storeSys.TryAddCurrency((doubloonStack, null), (console, store));

            var listing = store.FullListingsCatalog.FirstOrDefault(x => x.ID == DeterministicTestListingId);
            listingFound = listing != null;

            SEntMan.EventBus.RaiseLocalEvent(console, new StoreBuyListingMessage(DeterministicTestListingId, null) { Actor = buyer });
            balanceAfterBuy = store.Balance.GetValueOrDefault("Doubloon");

            foreach (var held in handsSys.EnumerateHeld(buyer).ToArray())
            {
                handsSys.TryDrop(buyer, held);
            }

            var beforeEntities = GetCurrencyEntities();
            SEntMan.EventBus.RaiseLocalEvent(console, new StoreRequestWithdrawMessage("Doubloon", 3) { Actor = buyer });
            balanceAfterWithdraw = store.Balance.GetValueOrDefault("Doubloon");

            newlySpawnedCurrencies = GetCurrencyEntities()
                .Where(uid => !beforeEntities.Contains(uid))
                .ToList();
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(addedIron, Is.True);
            Assert.That(addedDoubloon, Is.True);
            Assert.That(listingFound, Is.True, $"Expected deterministic listing '{DeterministicTestListingId}' to exist in PirateUplink catalog");
            Assert.That(balanceAfterBuy, Is.EqualTo(FixedPoint2.New(3)));
            Assert.That(balanceAfterWithdraw, Is.EqualTo(FixedPoint2.Zero));

            var byProto = newlySpawnedCurrencies
                .GroupBy(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? string.Empty)
                .ToDictionary(g => g.Key, g => g.Sum(uid => stackSys.GetCount(uid)));

            // При покупке за 1 ДБ списывается 1 железная монета (FIFO), а вывод остатка (3 ДБ) возвращает 2 Doubloon1 и 1 TreasureCoinIron.
            Assert.That(byProto.GetValueOrDefault("Doubloon1"), Is.EqualTo(2));
            Assert.That(byProto.GetValueOrDefault("TreasureCoinIron"), Is.EqualTo(1));
            Assert.That(byProto.Count, Is.EqualTo(2));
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
