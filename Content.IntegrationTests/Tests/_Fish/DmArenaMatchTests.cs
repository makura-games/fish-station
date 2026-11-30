using System.Linq;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.IntegrationTests.Fixtures;
using Content.Server._Fish.DmArena;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Shared._Fish.DmArena;
using Content.Shared.Mind;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Fish;

/// <summary>
/// Проверяет предзагрузку ДМ арены на 4-й минуте и открытие кнопки с таймером на 5-й минуте раунда.
/// </summary>
[TestFixture]
public sealed class DmArenaMatchTests : GameTest
{
    [Test]
    public async Task PreloadsAtFourMinutes_AndOpensButtonAtFiveMinutes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            DummyTicker = false,
            Dirty = true,
        });

        var server = pair.Server;
        var client = pair.Client;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var ticker = server.System<GameTicker>();
        var arena = server.System<DmArenaMatchSystem>();

        Assert.Multiple(() =>
        {
            Assert.That(cfg.GetCVar(DmArenaConfigVars.DmArenaOpenDelay), Is.EqualTo(4));
            Assert.That(cfg.GetCVar(DmArenaConfigVars.DmArenaPlayerOpenDelay), Is.EqualTo(5));
        });

        await pair.RunUntilSynced();

        var session = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        await server.WaitPost(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(server.System<SharedMindSystem>().TryGetMind(session, out var mindId, out var mind), Is.True);
            server.System<GhostSystem>().SpawnGhost((mindId, mind), canReturn: false);
        });

        await pair.RunSeconds(8);

        await client.WaitAssertion(() =>
        {
            var uiMan = client.ResolveDependency<IUserInterfaceManager>();
            var gui = uiMan.ActiveScreen?.GetWidget<GhostGui>();
            var button = gui?.FindControl<Button>("DmArenaButton");
            Assert.That(button, Is.Not.Null);
            Assert.That(button!.Disabled, Is.True);
            Assert.That(button.Text, Does.Match(@"4:\d{2}"));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.EntityQuery<DmArenaRuleComponent>().Count(), Is.EqualTo(0));
            Assert.That(arena.TryOpenLoadout(session), Is.False);
        });

        // После 4 минут правило стартует и заранее прогружает карту, но вход ещё закрыт до 5 минут.
        await pair.RunSeconds(237);

        await server.WaitAssertion(() =>
        {
            var rules = server.EntMan.EntityQuery<DmArenaRuleComponent>().ToList();
            Assert.That(rules, Has.Count.EqualTo(1));
            Assert.That(rules[0].Active, Is.True);
            Assert.That(arena.TryOpenLoadout(session), Is.False);
        });

        await client.WaitAssertion(() =>
        {
            var uiMan = client.ResolveDependency<IUserInterfaceManager>();
            var gui = uiMan.ActiveScreen?.GetWidget<GhostGui>();
            var button = gui?.FindControl<Button>("DmArenaButton");
            Assert.That(button, Is.Not.Null);
            Assert.That(button!.Disabled, Is.True);
            Assert.That(button.Text, Does.Match(@"0:\d{2}"));
        });

        // Через 5 минут кнопка разблокируется и призрак сразу может открыть выбор снаряжения.
        await pair.RunSeconds(62);

        await client.WaitAssertion(() =>
        {
            var uiMan = client.ResolveDependency<IUserInterfaceManager>();
            var gui = uiMan.ActiveScreen?.GetWidget<GhostGui>();
            var button = gui?.FindControl<Button>("DmArenaButton");
            Assert.That(button, Is.Not.Null);
            Assert.That(button!.Disabled, Is.False);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(arena.TryOpenLoadout(session), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
