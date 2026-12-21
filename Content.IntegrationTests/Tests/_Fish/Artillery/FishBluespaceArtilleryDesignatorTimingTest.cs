#nullable enable
using System.Numerics;
using Content.Shared._Sunrise.BluespaceArtillery;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Fish.Artillery;

[TestFixture]
[TestOf(typeof(BluespaceArtilleryDesignatorComponent))]
public sealed class FishBluespaceArtilleryDesignatorTimingTest
{
    [Test]
    public async Task DesignatorDefaults_MatchAdjustedTimingAndLaserScale()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;

        EntityUid designator = default;
        EntityUid marker = default;
        EntityUid admin = default;
        var designatorHasComp = false;
        var markerHasComp = false;
        var adminHasComp = false;
        TimeSpan designatorTargeting = default;
        TimeSpan designatorStrike = default;
        float markerLifetime = default;
        TimeSpan adminTargeting = default;
        TimeSpan adminStrike = default;

        // Fish-start - спавн и удаление прототипов вынесены из WaitAssertion
        await server.WaitPost(() =>
        {
            designator = entMan.SpawnEntity("BluespaceArtilleryDesignator", MapCoordinates.Nullspace);
            designatorHasComp = entMan.TryGetComponent(designator, out BluespaceArtilleryDesignatorComponent? designatorComp);
            if (designatorComp != null)
            {
                designatorTargeting = designatorComp.TargetingDelay;
                designatorStrike = designatorComp.StrikeDelay;
            }

            marker = entMan.SpawnEntity("EffectBluespaceArtilleryTarget", MapCoordinates.Nullspace);
            markerHasComp = entMan.TryGetComponent(marker, out TimedDespawnComponent? despawn);
            if (despawn != null)
                markerLifetime = despawn.Lifetime;

            admin = entMan.SpawnEntity("AdminBluespaceArtilleryDesignator", MapCoordinates.Nullspace);
            adminHasComp = entMan.TryGetComponent(admin, out BluespaceArtilleryDesignatorComponent? adminComp);
            if (adminComp != null)
            {
                adminTargeting = adminComp.TargetingDelay;
                adminStrike = adminComp.StrikeDelay;
            }
        });

        await server.WaitAssertion(() =>
        {
            var defaults = new BluespaceArtilleryDesignatorComponent();
            Assert.That(defaults.TargetingDelay, Is.EqualTo(TimeSpan.FromSeconds(3)));
            Assert.That(defaults.StrikeDelay, Is.EqualTo(TimeSpan.FromSeconds(9)));

            Assert.That(designatorHasComp, Is.True);
            Assert.That(designatorTargeting, Is.EqualTo(TimeSpan.FromSeconds(3)));
            Assert.That(designatorStrike, Is.EqualTo(TimeSpan.FromSeconds(9)));

            Assert.That(markerHasComp, Is.True);
            Assert.That(markerLifetime, Is.EqualTo(12f));

            Assert.That(adminHasComp, Is.True);
            Assert.That(adminTargeting, Is.EqualTo(TimeSpan.Zero));
            Assert.That(adminStrike, Is.EqualTo(TimeSpan.FromSeconds(9)));
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(designator);
            entMan.DeleteEntity(marker);
            entMan.DeleteEntity(admin);
        });
        // Fish-end

        // Sprite — клиентский компонент; scale читаем из прототипа без спавна, чтобы не портить pool.
        await client.WaitAssertion(() =>
        {
            EntProtoId markerProto = "EffectBluespaceArtilleryTarget";
            var proto = client.ProtoMan.Index(markerProto);
            Assert.That(proto.TryComp(out SpriteComponent? sprite, client.EntMan.ComponentFactory), Is.True);
            Assert.That(sprite![0].Scale, Is.EqualTo(new Vector2(1f, 1f)));
        });

        await pair.CleanReturnAsync();
    }
}
