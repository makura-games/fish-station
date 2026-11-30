using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._Fish.Netrunner;
using Content.Server.Body.Components;
using Content.Server.Radio.Components;
using Content.Shared._Fish.Netrunner;
using Content.Shared.Implants;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Fish.Netrunner;

/// <summary>Captures delivered radio events on test receiver entities.</summary>
public sealed class NetrunnerRadioReceiveListenerSystem : TestListenerSystem<RadioReceiveEvent>;

public sealed partial class NetrunnerTest
{
    [Test]
    public async Task NeuralOverloadAfterFirstAnomalySendsLocationAlert()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid implant = default;
        EntityUid receiver = default;
        EntityUid airlock = default;
        EntityUid mindshieldTarget = default;
        var implants = SEntMan.System<SharedSubdermalImplantSystem>();

        await Server.WaitPost(() =>
        {
            var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.EnsureComponent<StationMemberComponent>(map.Grid).Station = station;

            user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
            SEntMan.System<TagSystem>().AddTag(user, InstantDoAftersTag);

            receiver = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.EnsureComponent<TestListenerComponent>(receiver);
            var activeRadio = SEntMan.EnsureComponent<ActiveRadioComponent>(receiver);
            activeRadio.Channels.Add("Binary");

            implant = implants.AddImplant(user, "FishNetrunnerImplant")!.Value;
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            resources.NeuralLinks = 30;
            var netrunner = SEntMan.System<NetrunnerSystem>();
            netrunner.TryBuyProgram((implant, resources), user, OpenAirlockAbility);
            netrunner.TryBuyProgram((implant, resources), user, NeuralOverload);

            var targetCoords = new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitX);
            SEntMan.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, targetCoords, map.Tile.Tile);
            airlock = SEntMan.SpawnEntity("Airlock", targetCoords);
            SetPowered(airlock);

            var victimCoords = new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + Vector2.UnitY);
            SEntMan.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, victimCoords, map.Tile.Tile);
            mindshieldTarget = SEntMan.SpawnEntity("MobHuman", victimCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(mindshieldTarget);
            implants.AddImplant(mindshieldTarget, "MindShieldImplant");

            // Пересекаем первый порог 30% обычным скриптом.
            resources.Trace = 20;
            Assert.That(netrunner.TryStartHack((implant, resources), user, airlock, OpenAirlockAbility), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var messages = SEntMan.System<NetrunnerRadioReceiveListenerSystem>()
                .GetEvents(receiver, ev => ev.Channel.ID == "Binary")
                .Select(ev => ev.Message)
                .ToList();

            Assert.That(resources.TraceTier, Is.EqualTo(1));
            Assert.That(messages, Has.Count.EqualTo(1));
            Assert.That(messages[0], Is.EqualTo(Loc.GetString("fish-netrunner-trace-alert")));
        });

        await Server.WaitPost(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            resources.ReadyAt = TimeSpan.Zero;
            resources.Ram = resources.MaxRam;
            // Сразу после первого объявления используем «Нейронную перегрузку» до 100% следа.
            Assert.That(SEntMan.System<NetrunnerSystem>().TryStartHack((implant, resources), user, mindshieldTarget, NeuralOverload), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var messages = SEntMan.System<NetrunnerRadioReceiveListenerSystem>()
                .GetEvents(receiver, ev => ev.Channel.ID == "Binary")
                .Select(ev => ev.Message)
                .ToList();

            Assert.That(resources.Trace, Is.EqualTo(100f));
            Assert.That(resources.TraceTier, Is.EqualTo(3));
            Assert.That(messages, Has.Count.EqualTo(2));
            Assert.That(messages[1], Is.Not.EqualTo(Loc.GetString("fish-netrunner-trace-alert")));
            Assert.That(messages[1], Does.Contain(Loc.GetString("fish-netrunner-trace-alert-location", ("position", string.Empty)).Split('.')[0]));
        });
    }

    [Test]
    public async Task TraceLocationAlertIgnoresJammerAndDefersWhenOffStation()
    {
        var stationMap = await Pair.CreateTestMap();
        var offStationMap = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid implant = default;
        EntityUid receiver = default;
        EntityUid offStationVictim = default;
        EntityUid stationVictim = default;
        var implants = SEntMan.System<SharedSubdermalImplantSystem>();

        await Server.WaitPost(() =>
        {
            var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.EnsureComponent<StationMemberComponent>(stationMap.Grid).Station = station;

            // Приёмник стоит далеко от глушилки (канал Binary имеет longRange: true).
            receiver = SEntMan.SpawnEntity(null, new MapCoordinates(new Vector2(200, 200), stationMap.MapId));
            SEntMan.EnsureComponent<TestListenerComponent>(receiver);
            var activeRadio = SEntMan.EnsureComponent<ActiveRadioComponent>(receiver);
            activeRadio.Channels.Add("Binary");

            // Сначала взлом вне станции: след 90%+, но TraceTier не должен «съесть» порог.
            user = SEntMan.SpawnEntity("MobHuman", offStationMap.GridCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(user);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
            SEntMan.System<TagSystem>().AddTag(user, InstantDoAftersTag);

            implant = implants.AddImplant(user, "FishNetrunnerImplant")!.Value;
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            resources.NeuralLinks = 30;
            var netrunner = SEntMan.System<NetrunnerSystem>();
            netrunner.TryBuyProgram((implant, resources), user, NeuralOverload);

            var offTargetCoords = new EntityCoordinates(offStationMap.GridCoords.EntityId, offStationMap.GridCoords.Position + Vector2.UnitX);
            SEntMan.System<SharedMapSystem>().SetTile(offStationMap.Grid, offStationMap.Grid.Comp, offTargetCoords, offStationMap.Tile.Tile);
            offStationVictim = SEntMan.SpawnEntity("MobHuman", offTargetCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(offStationVictim);
            implants.AddImplant(offStationVictim, "MindShieldImplant");

            Assert.That(netrunner.TryStartHack((implant, resources), user, offStationVictim, NeuralOverload), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var count = SEntMan.System<NetrunnerRadioReceiveListenerSystem>()
                .Count(receiver, ev => ev.Channel.ID == "Binary");

            Assert.That(resources.Trace, Is.GreaterThanOrEqualTo(89.9f));
            Assert.That(resources.TraceTier, Is.EqualTo(0), "Off-station trace must not consume the alert tier.");
            Assert.That(count, Is.EqualTo(0));
        });

        // Возвращаем оператора на станцию рядом с активной радиоглушилкой — оповещение всё равно должно прийти.
        await Server.WaitPost(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            resources.Trace = 95f;

            var jammer = SEntMan.SpawnEntity("RadioJammer", stationMap.GridCoords);
            SEntMan.EnsureComponent<ActiveRadioJammerComponent>(jammer);

            SEntMan.System<SharedTransformSystem>().SetCoordinates(user, stationMap.GridCoords);
        });

        await Pair.RunSeconds(0.5f);

        await Server.WaitAssertion(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var count = SEntMan.System<NetrunnerRadioReceiveListenerSystem>()
                .Count(receiver, ev => ev.Channel.ID == "Binary");

            Assert.That(resources.TraceTier, Is.EqualTo(3));
            Assert.That(count, Is.EqualTo(1), "Station alert must be delivered after entering station even next to a jammer.");
        });

        // Повторно проверим прямой взлом на станции прямо рядом с глушилкой после сброса гистерезиса.
        await Server.WaitPost(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            resources.Trace = 0f;
            resources.TraceTier = 0;
            resources.ReadyAt = TimeSpan.Zero;
            resources.Cooldowns.Clear();
            resources.Ram = resources.MaxRam;

            var victimCoords = new EntityCoordinates(stationMap.GridCoords.EntityId, stationMap.GridCoords.Position + Vector2.UnitX);
            SEntMan.System<SharedMapSystem>().SetTile(stationMap.Grid, stationMap.Grid.Comp, victimCoords, stationMap.Tile.Tile);
            stationVictim = SEntMan.SpawnEntity("MobHuman", victimCoords);
            SEntMan.RemoveComponent<RespiratorComponent>(stationVictim);
            implants.AddImplant(stationVictim, "MindShieldImplant");

            Assert.That(SEntMan.System<NetrunnerSystem>().TryStartHack((implant, resources), user, stationVictim, NeuralOverload), Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            var resources = SEntMan.GetComponent<NetrunnerImplantComponent>(implant);
            var count = SEntMan.System<NetrunnerRadioReceiveListenerSystem>()
                .Count(receiver, ev => ev.Channel.ID == "Binary");

            Assert.That(resources.TraceTier, Is.EqualTo(3));
            Assert.That(count, Is.EqualTo(2));
        });
    }
}
