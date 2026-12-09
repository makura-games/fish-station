#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._Fish.Artillery;
using Content.Shared._Fish.Artillery;
using Content.Shared._Sunrise.BluespaceArtillery;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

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

    [Test]
    public async Task Console_FireModeSelection_RadarRangeAndNonLoggingChecks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid console = default;
        EntityUid actor = default;
        Entity<MapGridComponent> nearGrid = default;
        Entity<MapGridComponent> farGrid = default;

        await server.WaitPost(() =>
        {
            var artillerySys = entMan.System<BluespaceArtillerySystem>();
            var accessSys = entMan.System<SharedAccessSystem>();
            var mapSys = entMan.System<SharedMapSystem>();
            var xformSys = entMan.System<SharedTransformSystem>();

            console = entMan.SpawnEntity("FishBluespaceArtilleryConsole", new MapCoordinates(Vector2.Zero, map.MapId));
            var consoleComp = entMan.GetComponent<BluespaceArtilleryConsoleComponent>(console);
            var accessReader = entMan.GetComponent<AccessReaderComponent>(console);

            actor = entMan.SpawnEntity("MobHuman", new MapCoordinates(Vector2.Zero, map.MapId));
            accessSys.TrySetTags(actor, ["FishSpecOpsOfficer"], entMan.EnsureComponent<AccessComponent>(actor));

            // Проверка выбора режима через TrySelectFireMode / CanSelectFireMode
            Assert.That(artillerySys.TrySelectFireMode((console, consoleComp), actor, 2), Is.True);
            Assert.That(consoleComp.SelectedFireMode, Is.EqualTo(2));
            Assert.That(artillerySys.TrySelectFireMode((console, consoleComp), actor, 99), Is.False);
            Assert.That(consoleComp.SelectedFireMode, Is.EqualTo(2));

            // Проверка, что неуспешный CanFire не пишет в AccessLog
            var logCountBeforeCanFire = accessReader.AccessLog.Count;
            Assert.That(artillerySys.CanFire((console, consoleComp), actor, quiet: true), Is.False);
            Assert.That(accessReader.AccessLog.Count, Is.EqualTo(logCountBeforeCanFire));

            nearGrid = mapSys.CreateGridEntity(map.MapId);
            farGrid = mapSys.CreateGridEntity(map.MapId);
            xformSys.SetWorldPosition(farGrid, new Vector2(SharedBluespaceArtillerySystem.MaxRadarRange + 500f, 0f));

            for (var x = 0; x < 5; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    mapSys.SetTile(nearGrid, nearGrid, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(farGrid, farGrid, new Vector2i(x, y), new Tile(1));
                }
            }
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var artillerySys = entMan.System<BluespaceArtillerySystem>();
            var consoleComp = entMan.GetComponent<BluespaceArtilleryConsoleComponent>(console);

            // Проверка ограничения захвата областью радара (MaxRadarRange)
            Assert.That(artillerySys.TrySelectTargetObject((console, consoleComp), actor, nearGrid), Is.True);
            Assert.That(artillerySys.TrySelectTargetObject((console, consoleComp), actor, farGrid), Is.False);
            Assert.That(consoleComp.TargetObject, Is.EqualTo(nearGrid.Owner));

            entMan.DeleteEntity(actor);
            entMan.DeleteEntity(nearGrid);
            entMan.DeleteEntity(farGrid);
            entMan.DeleteEntity(console);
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
