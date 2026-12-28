using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._Fish.GameRules;

/// <summary>
/// Проверяет согласованность правил режима Dynamic при низком онлайне и корректный fallback после завершения правил.
/// </summary>
[TestFixture]
public sealed class DynamicRuleLowPopTests : GameTest
{
    private static readonly EntProtoId DynamicRuleProto = "DynamicRule";
    private static readonly EntProtoId RevolutionaryProto = "Revolutionary";
    private static readonly EntProtoId TraitorProto = "Traitor";

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        InLobby = true,
    };

    [Test]
    public async Task DynamicRule_AtFivePlayers_NeverSelectsRulesRequiringMorePlayers()
    {
        var pair = Pair;
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var dynamicRule = server.System<DynamicRuleSystem>();
        var random = server.ResolveDependency<IRobustRandom>();
        var protoMan = server.ProtoMan;

        await server.AddDummySessions(4);
        await pair.RunUntilSynced();

        var playerCount = 0;
        var violations = new List<string>();

        await server.WaitPost(() =>
        {
            playerCount = server.ResolveDependency<ISharedPlayerManager>().PlayerCount;
            var ruleUid = ticker.AddGameRule(DynamicRuleProto);
            var dynamicComp = server.EntMan.GetComponent<DynamicRuleComponent>(ruleUid);

            for (var seed = 1; seed <= 200; seed++)
            {
                random.SetSeed(seed);
                dynamicRule.SetBudget((ruleUid, dynamicComp), 350f);

                foreach (var selectedRule in dynamicRule.DryRun((ruleUid, dynamicComp)))
                {
                    if (!protoMan.TryIndex(selectedRule, out var proto))
                    {
                        violations.Add($"Missing prototype {selectedRule} (seed={seed})");
                        continue;
                    }

                    if (proto.TryComp<GameRuleComponent>(out var gameRule, server.EntMan.ComponentFactory) &&
                        gameRule.MinPlayers > 5)
                    {
                        violations.Add($"{selectedRule} requires minPlayers={gameRule.MinPlayers} at 5 players (seed={seed})");
                    }
                }
            }

            ticker.ClearGameRules();
        });

        Assert.That(playerCount, Is.EqualTo(5));
        Assert.That(violations, Is.Empty);
    }

    [Test]
    public async Task EndedGameRule_DoesNotCancel_SubsequentRoundStartAttempt()
    {
        var pair = Pair;
        var server = pair.Server;
        var ticker = server.System<GameTicker>();

        await server.AddDummySessions(4);
        await pair.RunUntilSynced();

        var failedAttemptCancelled = false;
        var fallbackAttemptCancelled = true;

        await server.WaitPost(() =>
        {
            var players = server.ResolveDependency<ISharedPlayerManager>().Sessions.ToArray();
            ticker.AddGameRule(RevolutionaryProto);

            var failedAttempt = new RoundStartAttemptEvent(players, forced: false);
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, failedAttempt);
            failedAttemptCancelled = failedAttempt.Cancelled;

            ticker.ClearGameRules();
            ticker.AddGameRule(TraitorProto);

            var fallbackAttempt = new RoundStartAttemptEvent(players, forced: false);
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, fallbackAttempt);
            fallbackAttemptCancelled = fallbackAttempt.Cancelled;

            ticker.ClearGameRules();
        });

        Assert.That(failedAttemptCancelled, Is.True);
        Assert.That(fallbackAttemptCancelled, Is.False);
    }
}
