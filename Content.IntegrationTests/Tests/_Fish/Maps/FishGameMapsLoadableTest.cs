using System;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Robust.Shared.EntitySerialization;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Fish.Maps;

/// <summary>
/// Карты пула Fish и остальные станционные карты Fish должны загружаться с MapInit.
/// Официальный PostMapInitTest проверяет только три карты Sunrise и не покрывает этот набор.
/// </summary>
[TestFixture]
[NonParallelizable] // Fish-edit - полная загрузка станционной карты держит много сущностей
public sealed class FishGameMapsLoadableTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
    };

    private static readonly string[] FishGameMaps =
    [
        "FishDelta",
        "FishIrefit",
        "FishBox",
        "FishSuharik",
        "FishRefinery",
        "FishMarathon",
        "FishOasis",
        "FishPlasma",
        "FishBagel",
        "FishCase",
        "FishSnowball",
        "FishPacked",
        "FishTerraIsland",
        "FishGeltaStation",
        "FishBarratry",
        "FishIshimura",
        "FishCentComm",
    ];

    [Test]
    [TestCaseSource(nameof(FishGameMaps))]
    [EnsureCVar(Side.Server, typeof(CCVars), nameof(CCVars.GridFill), false)]
    public async Task FishGameMapLoadsAndInitializes(string mapProto)
    {
        var server = Pair.Server;
        var ticker = server.System<GameTicker>();
        var mapSystem = server.System<SharedMapSystem>();
        MapId mapId = default;
        var hasGrids = false;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.HasIndex<GameMapPrototype>(mapProto), Is.True,
                $"Прототип игровой карты {mapProto} отсутствует.");
        });

        await server.WaitPost(() =>
        {
            try
            {
                var opts = DeserializationOptions.Default with { InitializeMaps = true };
                ticker.LoadGameMap(server.ProtoMan.Index<GameMapPrototype>(mapProto), out mapId, opts);
            }
            catch (Exception ex)
            {
                throw new Exception($"Не удалось загрузить карту {mapProto}", ex);
            }

            hasGrids = mapSystem.GetAllGrids(mapId).Any();

            try
            {
                mapSystem.DeleteMap(mapId);
            }
            catch (Exception ex)
            {
                throw new Exception($"Не удалось удалить карту {mapProto}", ex);
            }
        });

        Assert.That(hasGrids, Is.True, $"Карта {mapProto} загрузилась без гридов.");
    }
}
