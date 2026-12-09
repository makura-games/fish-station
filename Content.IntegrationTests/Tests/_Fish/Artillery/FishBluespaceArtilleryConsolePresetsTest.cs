#nullable enable
using System.Collections.Generic;
using Content.Server._Fish.Artillery;
using Content.Shared._Fish.Artillery;
using Content.Shared._Sunrise.BluespaceArtillery;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Fish.Artillery;

[TestFixture]
[TestOf(typeof(BluespaceArtilleryConsoleComponent))]
public sealed class FishBluespaceArtilleryConsolePresetsTest
{
    [Test]
    public async Task DesignatorAndConsole_HaveUpdatedPresets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var designator = entMan.SpawnEntity("BluespaceArtilleryDesignator", MapCoordinates.Nullspace);
            Assert.That(entMan.TryGetComponent(designator, out BluespaceArtilleryDesignatorComponent? designatorComp), Is.True);
            AssertModesMatchUpdatedPresets(designatorComp!.FireModes);
            entMan.DeleteEntity(designator);

            var console = entMan.SpawnEntity("FishBluespaceArtilleryConsole", MapCoordinates.Nullspace);
            Assert.That(entMan.TryGetComponent(console, out BluespaceArtilleryConsoleComponent? consoleComp), Is.True);
            var artillerySys = entMan.System<BluespaceArtillerySystem>();
            var consoleModes = artillerySys.GetFireModes(consoleComp!);
            AssertModesMatchUpdatedPresets(consoleModes);

            Assert.That(artillerySys.TryGetSelectedFireMode(consoleComp!, out var initialMode), Is.True);
            Assert.That(initialMode.ExplosionType.Id, Is.EqualTo("BluespaceArtilleryHE"));

            entMan.DeleteEntity(console);

            var artillery = entMan.SpawnEntity("FishBluespaceArtillery", MapCoordinates.Nullspace);
            Assert.That(entMan.TryGetComponent(artillery, out BluespaceArtilleryComponent? artilleryComp), Is.True);
            Assert.That(artilleryComp!.CooldownDuration, Is.EqualTo(300f));
            entMan.DeleteEntity(artillery);
        });

        await pair.CleanReturnAsync();
    }

    private static void AssertModesMatchUpdatedPresets(IReadOnlyList<BluespaceArtilleryFireMode> modes)
    {
        Assert.That(modes, Has.Count.EqualTo(3));

        Assert.Multiple(() =>
        {
            Assert.That(modes[0].ExplosionType.Id, Is.EqualTo("BluespaceArtilleryHE"));
            Assert.That(modes[0].TotalIntensity, Is.EqualTo(2000f));
            Assert.That(modes[0].IntensitySlope, Is.EqualTo(15f));
            Assert.That(modes[0].MaxIntensity, Is.EqualTo(80f));
            Assert.That(modes[0].CanCreateVacuum, Is.True);

            Assert.That(modes[1].ExplosionType.Id, Is.EqualTo("BluespaceArtilleryFrag"));
            Assert.That(modes[1].TotalIntensity, Is.EqualTo(1700f));
            Assert.That(modes[1].IntensitySlope, Is.EqualTo(5f));
            Assert.That(modes[1].MaxIntensity, Is.EqualTo(25f));
            Assert.That(modes[1].CanCreateVacuum, Is.False);

            Assert.That(modes[2].ExplosionType.Id, Is.EqualTo("BluespaceArtilleryCluster"));
            Assert.That(modes[2].TotalIntensity, Is.EqualTo(3300f));
            Assert.That(modes[2].IntensitySlope, Is.EqualTo(15f));
            Assert.That(modes[2].MaxIntensity, Is.EqualTo(15f));
            Assert.That(modes[2].CanCreateVacuum, Is.False);
        });
    }
}
