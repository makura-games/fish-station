#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.Electrocution;
using Content.Shared._Fish.Zeus;
using Content.Shared.Electrocution;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Fish.Zeus;

[TestFixture]
public sealed class ZeusLightningImplantTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task NewFishPrototypes_SpawnAndDelete()
    {
        var map = await Pair.CreateTestMap();
        string[] prototypes =
        [
            "FishClothingHeadHatEmpireSith",
            "FishClothingOuterCoatEmpireSith",
            "FishClothingUniformJumpsuitEmpireSith",
            "FishClothingHandsGlovesEmpireSith",
            "FishClothingNeckCloakEmpireSith",
            "FishZeusLightningBurstImplant",
            "FishZeusLightningStrikeImplant",
            "FishZeusLightningBoltImplant",
            "FishActionZeusLightningBurst",
            "FishActionZeusLightningStrike",
            "FishActionZeusLightningBolt",
            "FishLightningZeus",
            "FishLightningZeusAnchor",
        ];

        await Server.WaitPost(() =>
        {
            foreach (var proto in prototypes)
            {
                var uid = SSpawnAtPosition(proto, map.GridCoords);
                Assert.That(SEntMan.EntityExists(uid), Is.True, proto);
                SEntMan.DeleteEntity(uid);
            }
        });
    }

    [Test]
    public async Task UseInHand_ImplantsSelf_AndGrantsImmunity()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid implant = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            implant = SSpawnAtPosition("FishZeusLightningBurstImplant", map.GridCoords);
            Assert.That(Server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>()
                .TryPickupAnyHand(user, implant), Is.True);

            var use = new UseInHandEvent(user);
            SEntMan.EventBus.RaiseLocalEvent(implant, use);
            Assert.That(use.Handled, Is.True);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(implant), Is.True);
            Assert.That(SEntMan.HasComponent<ImplantedComponent>(user), Is.True);
            Assert.That(SEntMan.HasComponent<ZeusElectricityImmunityComponent>(user), Is.True);
            var implanted = SEntMan.GetComponent<ImplantedComponent>(user);
            Assert.That(implanted.ImplantContainer.ContainedEntities, Does.Contain(implant));
        });
    }

    [Test]
    public async Task Immunity_BlocksElectrocution_UntilLastImplantRemoved()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid burst = default;
        EntityUid bolt = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            var implants = Server.System<SharedSubdermalImplantSystem>();
            burst = implants.AddImplant(user, "FishZeusLightningBurstImplant")!.Value;
            bolt = implants.AddImplant(user, "FishZeusLightningBoltImplant")!.Value;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ZeusElectricityImmunityComponent>(user), Is.True);
            var electrocution = Server.System<ElectrocutionSystem>();
            Assert.That(electrocution.TryDoElectrocution(user, null, 20, System.TimeSpan.FromSeconds(2), true), Is.False);

            Server.System<SharedSubdermalImplantSystem>().ForceRemove(user, burst);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ZeusElectricityImmunityComponent>(user), Is.True);
            Server.System<SharedSubdermalImplantSystem>().ForceRemove(user, bolt);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ZeusElectricityImmunityComponent>(user), Is.False);
            var electrocution = Server.System<ElectrocutionSystem>();
            Assert.That(electrocution.TryDoElectrocution(user, null, 10, System.TimeSpan.FromSeconds(2), true), Is.True);
        });
    }

    [Test]
    public async Task ZeusLightning_IgnoresInsulatedGloves()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid gloves = default;
        EntityUid lightning = default;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            gloves = SSpawnAtPosition("ClothingHandsGlovesColorYellow", map.GridCoords);
            Assert.That(Server.System<Content.Shared.Inventory.InventorySystem>()
                .TryEquip(user, gloves, "gloves", force: true), Is.True);

            lightning = SSpawnAtPosition("FishLightningZeus", map.GridCoords);
            var electrified = SEntMan.GetComponent<ElectrifiedComponent>(lightning);
            Assert.That(electrified.IgnoreInsulation, Is.True);
            Assert.That(electrified.IgnoreResistances, Is.True);

            var electrocution = Server.System<ElectrocutionSystem>();
            Assert.That(electrocution.TryDoElectrocution(user, lightning, 15, System.TimeSpan.FromSeconds(2), true,
                ignoreInsulation: true, ignoreResistances: true), Is.True);
        });
    }
}
