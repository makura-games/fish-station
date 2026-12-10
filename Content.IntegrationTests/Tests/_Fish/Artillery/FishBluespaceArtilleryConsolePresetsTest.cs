#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Fish.Artillery;
using Content.Server.Salvage.Expeditions;
using Content.Shared._Fish.Artillery;
using Content.Shared._Sunrise.BluespaceArtillery;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Roles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Artillery;

[TestFixture]
[TestOf(typeof(BluespaceArtilleryConsoleComponent))]
public sealed class FishBluespaceArtilleryConsolePresetsTest
{
    private static readonly ProtoId<TagPrototype> StructureTag = "Structure";

    [Test]
    public async Task DesignatorAndConsole_HaveUpdatedPresets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var protoMan = server.ProtoMan;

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

            // Проверка, что ЛЦУ БСА выдан только лидеру Гамма
            AssertHasDesignator(protoMan, "ERTLeaderGearGamma", true);
            AssertHasDesignator(protoMan, "ERTLeaderGearAmber", false);
            AssertHasDesignator(protoMan, "ERTLeaderGearRed", false);
            AssertHasDesignator(protoMan, "ERTLeaderGearEVA", false);
            AssertHasDesignator(protoMan, "ERTLeaderGearArmed", false);
            AssertHasDesignator(protoMan, "CBURNLeaderGear", false);

            // Проверка сохранения тега Structure у новых консолей связи
            var tagSys = entMan.System<TagSystem>();
            var dsoComms = entMan.SpawnEntity("FishComputerCommsDso", MapCoordinates.Nullspace);
            var specOpsComms = entMan.SpawnEntity("FishComputerCommsSpecOps", MapCoordinates.Nullspace);
            Assert.That(tagSys.HasTag(dsoComms, StructureTag), Is.True);
            Assert.That(tagSys.HasTag(specOpsComms, StructureTag), Is.True);
            entMan.DeleteEntity(dsoComms);
            entMan.DeleteEntity(specOpsComms);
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
        Entity<MapGridComponent> asteroidGrid = default;
        Entity<MapGridComponent> stationGrid = default;
        Entity<MapGridComponent> iffShuttleGrid = default;
        Entity<MapGridComponent> salvageShuttleGrid = default;
        Entity<MapGridComponent> podShuttleGrid = default;
        Entity<MapGridComponent> stealthShuttleGrid = default;
        Entity<MapGridComponent> farGrid = default;

        var selectValidMode = false;
        var modeAfterValid = -1;
        var selectInvalidMode = true;
        var modeAfterInvalid = -1;
        var logCountBeforeCanFire = 0;
        var canFireResult = true;
        var logCountAfterCanFire = -1;
        var selectAsteroidResult = true;
        var selectStealthResult = true;
        var selectFarResult = true;
        var selectStationResult = false;
        var selectSalvageShuttleResult = false;
        var selectPodShuttleResult = false;
        var selectIffShuttleResult = false;
        var setCoordsInvalidResult = true;
        var setCoordsValidResult = false;
        var setPreviewResult = false;

        await server.WaitPost(() =>
        {
            var artillerySys = entMan.System<BluespaceArtillerySystem>();
            var accessSys = entMan.System<SharedAccessSystem>();
            var mapSys = entMan.System<SharedMapSystem>();
            var shuttleSys = entMan.System<SharedShuttleSystem>();
            var xformSys = entMan.System<SharedTransformSystem>();

            console = entMan.SpawnEntity("FishBluespaceArtilleryConsole", new MapCoordinates(Vector2.Zero, map.MapId));
            var consoleComp = entMan.GetComponent<BluespaceArtilleryConsoleComponent>(console);
            var accessReader = entMan.GetComponent<AccessReaderComponent>(console);

            actor = entMan.SpawnEntity("MobHuman", new MapCoordinates(Vector2.Zero, map.MapId));
            accessSys.TrySetTags(actor, ["FishSpecOpsOfficer"], entMan.EnsureComponent<AccessComponent>(actor));

            selectValidMode = artillerySys.TrySelectFireMode((console, consoleComp), actor, 2);
            modeAfterValid = consoleComp.SelectedFireMode;
            selectInvalidMode = artillerySys.TrySelectFireMode((console, consoleComp), actor, 99);
            modeAfterInvalid = consoleComp.SelectedFireMode;

            logCountBeforeCanFire = accessReader.AccessLog.Count;
            canFireResult = artillerySys.CanFire((console, consoleComp), actor, quiet: true);
            logCountAfterCanFire = accessReader.AccessLog.Count;

            asteroidGrid = mapSys.CreateGridEntity(map.MapId);
            stationGrid = mapSys.CreateGridEntity(map.MapId);
            entMan.EnsureComponent<StationMemberComponent>(stationGrid);

            iffShuttleGrid = mapSys.CreateGridEntity(map.MapId);
            shuttleSys.SetIFFColor(iffShuttleGrid, IFFComponent.IFFColor);

            salvageShuttleGrid = mapSys.CreateGridEntity(map.MapId);
            entMan.EnsureComponent<SalvageShuttleComponent>(salvageShuttleGrid);

            podShuttleGrid = mapSys.CreateGridEntity(map.MapId);

            stealthShuttleGrid = mapSys.CreateGridEntity(map.MapId);
            shuttleSys.AddIFFFlag(stealthShuttleGrid, IFFFlags.HideLabel);

            farGrid = mapSys.CreateGridEntity(map.MapId);
            shuttleSys.SetIFFColor(farGrid, IFFComponent.IFFColor);
            xformSys.SetWorldPosition(farGrid, new Vector2(SharedBluespaceArtillerySystem.MaxRadarRange + 500f, 0f));

            for (var x = 0; x < 5; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    mapSys.SetTile(asteroidGrid, asteroidGrid, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(stationGrid, stationGrid, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(iffShuttleGrid, iffShuttleGrid, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(salvageShuttleGrid, salvageShuttleGrid, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(podShuttleGrid, podShuttleGrid, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(stealthShuttleGrid, stealthShuttleGrid, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(farGrid, farGrid, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.SpawnEntity("ComputerShuttleSyndie", new EntityCoordinates(podShuttleGrid, 2.5f, 2.5f));
            entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(stealthShuttleGrid, 2.5f, 2.5f));
        });

        await server.WaitRunTicks(2);

        await server.WaitPost(() =>
        {
            var artillerySys = entMan.System<BluespaceArtillerySystem>();
            var consoleComp = entMan.GetComponent<BluespaceArtilleryConsoleComponent>(console);

            selectAsteroidResult = artillerySys.TrySelectTargetObject((console, consoleComp), actor, asteroidGrid);
            selectStealthResult = artillerySys.TrySelectTargetObject((console, consoleComp), actor, stealthShuttleGrid);
            selectFarResult = artillerySys.TrySelectTargetObject((console, consoleComp), actor, farGrid);
            selectStationResult = artillerySys.TrySelectTargetObject((console, consoleComp), actor, stationGrid);
            selectSalvageShuttleResult = artillerySys.TrySelectTargetObject((console, consoleComp), actor, salvageShuttleGrid);
            selectPodShuttleResult = artillerySys.TrySelectTargetObject((console, consoleComp), actor, podShuttleGrid);
            selectIffShuttleResult = artillerySys.TrySelectTargetObject((console, consoleComp), actor, iffShuttleGrid);
        });

        await server.WaitAssertion(() =>
        {
            var consoleComp = entMan.GetComponent<BluespaceArtilleryConsoleComponent>(console);

            Assert.Multiple(() =>
            {
                Assert.That(selectValidMode, Is.True);
                Assert.That(modeAfterValid, Is.EqualTo(2));
                Assert.That(selectInvalidMode, Is.False);
                Assert.That(modeAfterInvalid, Is.EqualTo(2));

                Assert.That(canFireResult, Is.False);
                Assert.That(logCountAfterCanFire, Is.EqualTo(logCountBeforeCanFire));

                Assert.That(selectAsteroidResult, Is.False);
                Assert.That(selectStealthResult, Is.False);
                Assert.That(selectFarResult, Is.False);
                Assert.That(selectStationResult, Is.True);
                Assert.That(selectSalvageShuttleResult, Is.True);
                Assert.That(selectPodShuttleResult, Is.True);
                Assert.That(selectIffShuttleResult, Is.True);
                Assert.That(consoleComp.TargetObject, Is.EqualTo(iffShuttleGrid.Owner));
            });
        });

        await server.WaitPost(() =>
        {
            var artillerySys = entMan.System<BluespaceArtillerySystem>();
            var consoleComp = entMan.GetComponent<BluespaceArtilleryConsoleComponent>(console);

            setCoordsInvalidResult = artillerySys.TrySetCoords((console, consoleComp), actor, new ArtilleryVector2(float.NaN, 0f));
            setCoordsValidResult = artillerySys.TrySetCoords((console, consoleComp), actor, new ArtilleryVector2(10f, 20f));
            setPreviewResult = artillerySys.TrySetPreview((console, consoleComp), actor, true);
        });

        await server.WaitAssertion(() =>
        {
            var consoleComp = entMan.GetComponent<BluespaceArtilleryConsoleComponent>(console);

            Assert.Multiple(() =>
            {
                Assert.That(setCoordsInvalidResult, Is.False);
                Assert.That(setCoordsValidResult, Is.True);
                Assert.That(consoleComp.TargetObject, Is.Null);
                Assert.That(consoleComp.TargetCoordinates.X, Is.EqualTo(10f));
                Assert.That(consoleComp.TargetCoordinates.Y, Is.EqualTo(20f));
                Assert.That(setPreviewResult, Is.True);
                Assert.That(consoleComp.PreviewEnabled, Is.True);
            });
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(actor);
            entMan.DeleteEntity(asteroidGrid);
            entMan.DeleteEntity(stationGrid);
            entMan.DeleteEntity(iffShuttleGrid);
            entMan.DeleteEntity(stealthShuttleGrid);
            entMan.DeleteEntity(farGrid);
            entMan.DeleteEntity(console);
        });

        await pair.CleanReturnAsync();
    }

    private static void AssertHasDesignator(IPrototypeManager protoMan, string gearId, bool expected)
    {
        var gear = protoMan.Index<StartingGearPrototype>(gearId);
        var hasDesignator = gear.Storage.Values.Any(items => items.Contains("BluespaceArtilleryDesignator"));
        Assert.That(hasDesignator, Is.EqualTo(expected), $"StartingGear '{gearId}' designator mismatch.");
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
