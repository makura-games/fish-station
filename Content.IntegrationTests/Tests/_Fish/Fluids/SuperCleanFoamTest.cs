using Content.Server._Fish.Fluids.EntitySystems;
using Content.Server.Light.EntitySystems;
using Content.Shared.Explosion.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Trigger.Components.Effects;
using Content.Shared.Trigger.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Fish.Fluids;

[TestFixture]
[TestOf(typeof(SuperCleanFoamSystem))]
public sealed class SuperCleanFoamTest
{
    /// <summary>
    /// Проверяет, что срабатывание снаряда Cleanade и супер-Cleanade не взрывается,
    /// не ломает лампочки в светильниках и на полу, а также что суперпена не удаляет рабочие лампочки.
    /// </summary>
    [TestCase("BulletGrenadeCleanade")]
    [TestCase("FishBulletSuperGrenadeCleanade")]
    public async Task CleanadeProjectileDoesNotBreakOrRemoveWorkingLights(string projectileProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var lights = entMan.System<PoweredLightSystem>();
        var trigger = entMan.System<TriggerSystem>();

        var map = await pair.CreateTestMap();

        EntityUid fixture = default;
        EntityUid brokenFixture = default;
        EntityUid brokenFixtureBulb = default;
        EntityUid looseWorkingBulb = default;
        EntityUid looseBrokenBulb = default;
        EntityUid trash = default;
        EntityUid projectile = default;

        await server.WaitPost(() =>
        {
            fixture = entMan.SpawnEntity("Poweredlight", map.GridCoords);
            brokenFixture = entMan.SpawnEntity("Poweredlight", map.GridCoords);
            lights.TryDestroyBulb(brokenFixture);
            brokenFixtureBulb = lights.GetBulb(brokenFixture)!.Value;
            looseWorkingBulb = entMan.SpawnEntity("LightBulb", map.GridCoords);
            looseBrokenBulb = entMan.SpawnEntity("LightBulbBroken", map.GridCoords);
            trash = entMan.SpawnEntity("TrashBananaPeel", map.GridCoords);
            projectile = entMan.SpawnEntity(projectileProto, map.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ExplosiveComponent>(projectile), Is.False);
            Assert.That(entMan.HasComponent<ExplodeOnTriggerComponent>(projectile), Is.False);
        });

        await server.WaitPost(() =>
        {
            trigger.Trigger(projectile);
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(projectile), Is.True);

            // Лампочка в рабочем светильнике должна остаться на месте и в рабочем состоянии.
            var fixtureBulb = lights.GetBulb(fixture);
            Assert.That(fixtureBulb, Is.Not.Null);
            Assert.That(entMan.Deleted(fixtureBulb!.Value), Is.False);
            Assert.That(entMan.GetComponent<LightBulbComponent>(fixtureBulb.Value).State, Is.EqualTo(LightBulbState.Normal));

            // Рабочая лампочка на полу не должна ни разбиться, ни удалиться.
            Assert.That(entMan.Deleted(looseWorkingBulb), Is.False);
            Assert.That(entMan.GetComponent<LightBulbComponent>(looseWorkingBulb).State, Is.EqualTo(LightBulbState.Normal));

            // Суперпена должна удалить мусор, сломанную лампочку на полу и сломанную лампочку в светильнике, обычная пена — оставить.
            var isSuper = projectileProto == "FishBulletSuperGrenadeCleanade";
            Assert.That(entMan.Deleted(looseBrokenBulb), Is.EqualTo(isSuper));
            Assert.That(entMan.Deleted(trash), Is.EqualTo(isSuper));
            Assert.That(entMan.Deleted(brokenFixtureBulb), Is.EqualTo(isSuper));
            Assert.That(lights.GetBulb(brokenFixture) == null, Is.EqualTo(isSuper));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет, что суперпена убирает сломанные и перегоревшие лампочки из светильников,
    /// удаляет мусор на полу, но не трогает рабочие лампочки (ни в светильниках, ни на полу).
    /// </summary>
    [Test]
    public async Task SuperCleanFoamRemovesBrokenBulbsFromFixturesButPreservesWorkingBulbs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var lights = entMan.System<PoweredLightSystem>();
        var bulbs = entMan.System<SharedLightBulbSystem>();

        var map = await pair.CreateTestMap();

        EntityUid workingFixture = default;
        EntityUid brokenFixture = default;
        EntityUid brokenFixtureBulb = default;
        EntityUid burnedFixture = default;
        EntityUid burnedFixtureBulb = default;
        EntityUid looseWorkingBulb = default;
        EntityUid looseBrokenBulb = default;
        EntityUid trash = default;

        await server.WaitPost(() =>
        {
            workingFixture = entMan.SpawnEntity("Poweredlight", map.GridCoords);

            brokenFixture = entMan.SpawnEntity("Poweredlight", map.GridCoords);
            lights.TryDestroyBulb(brokenFixture);
            brokenFixtureBulb = lights.GetBulb(brokenFixture)!.Value;

            burnedFixture = entMan.SpawnEntity("Poweredlight", map.GridCoords);
            burnedFixtureBulb = lights.GetBulb(burnedFixture)!.Value;
            bulbs.SetState(burnedFixtureBulb, LightBulbState.Burned);

            looseWorkingBulb = entMan.SpawnEntity("LightBulb", map.GridCoords);
            looseBrokenBulb = entMan.SpawnEntity("LightBulbBroken", map.GridCoords);
            trash = entMan.SpawnEntity("TrashBananaPeel", map.GridCoords);

            entMan.SpawnEntity("FishSuperCleanFoam", map.GridCoords);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            // Рабочая лампочка в светильнике должна остаться на месте.
            var workingBulb = lights.GetBulb(workingFixture);
            Assert.That(workingBulb, Is.Not.Null);
            Assert.That(entMan.Deleted(workingBulb!.Value), Is.False);
            Assert.That(entMan.GetComponent<LightBulbComponent>(workingBulb.Value).State, Is.EqualTo(LightBulbState.Normal));

            // Сломанная и перегоревшая лампочки в светильниках должны быть удалены.
            Assert.That(entMan.Deleted(brokenFixtureBulb), Is.True);
            Assert.That(lights.GetBulb(brokenFixture), Is.Null);
            Assert.That(entMan.Deleted(burnedFixtureBulb), Is.True);
            Assert.That(lights.GetBulb(burnedFixture), Is.Null);

            // Рабочая лампочка на полу не удаляется, сломанная и мусор — удаляются.
            Assert.That(entMan.Deleted(looseWorkingBulb), Is.False);
            Assert.That(entMan.Deleted(looseBrokenBulb), Is.True);
            Assert.That(entMan.Deleted(trash), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет, что длительность суперпены увеличена на 1 секунду
    /// у ручной супер-гранаты и гранатомётного супер-снаряда.
    /// </summary>
    [TestCase("FishBulletSuperGrenadeCleanade", 8)]
    [TestCase("FishSuperCleanade", 16)]
    public async Task SuperCleanadeHasIncreasedDuration(string protoId, double expectedSeconds)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid entity = default;

        await server.WaitPost(() =>
        {
            entity = entMan.SpawnEntity(protoId, map.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            var smokeTrigger = entMan.GetComponent<SmokeOnTriggerComponent>(entity);
            Assert.That(smokeTrigger.Duration, Is.EqualTo(TimeSpan.FromSeconds(expectedSeconds)));
        });

        await pair.CleanReturnAsync();
    }
}
