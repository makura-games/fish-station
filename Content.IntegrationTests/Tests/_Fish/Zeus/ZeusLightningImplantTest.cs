#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server._Fish.Zeus;
using Content.Server.Electrocution;
using Content.Server.EnergyDome;
using Content.Shared._Fish.Zeus;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Systems;
using Content.Shared.Electrocution;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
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

        var spawned = new EntityUid[prototypes.Length];
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < prototypes.Length; i++)
                spawned[i] = SSpawnAtPosition(prototypes[i], map.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < prototypes.Length; i++)
                Assert.That(SEntMan.EntityExists(spawned[i]), Is.True, prototypes[i]);
        });

        await Server.WaitPost(() =>
        {
            foreach (var uid in spawned)
                SEntMan.DeleteEntity(uid);
        });
    }

    [Test]
    public async Task UseInHand_ImplantsSelf_AndGrantsImmunity()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid implant = default;
        var pickedUp = false;
        var handled = false;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            implant = SSpawnAtPosition("FishZeusLightningBurstImplant", map.GridCoords);
            pickedUp = Server.System<SharedHandsSystem>().TryPickupAnyHand(user, implant);

            var use = new UseInHandEvent(user);
            SEntMan.EventBus.RaiseLocalEvent(implant, use);
            handled = use.Handled;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(pickedUp, Is.True);
            Assert.That(handled, Is.True);
            Assert.That(SEntMan.EntityExists(implant), Is.True);
            Assert.That(SEntMan.HasComponent<ImplantedComponent>(user), Is.True);
            Assert.That(SEntMan.HasComponent<ZeusElectricityImmunityComponent>(user), Is.True);
            var implanted = SEntMan.GetComponent<ImplantedComponent>(user);
            Assert.That(implanted.ImplantContainer.ContainedEntities, Does.Contain(implant));
        });
    }

    [Test]
    public async Task UseInHand_DoesNotImplantIpc()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid implant = default;
        var pickedUp = false;
        var handled = false;

        await Server.WaitPost(() =>
        {
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            implant = SSpawnAtPosition("FishZeusLightningBurstImplant", map.GridCoords);
            pickedUp = Server.System<SharedHandsSystem>().TryPickupAnyHand(ipc, implant);

            var use = new UseInHandEvent(ipc);
            SEntMan.EventBus.RaiseLocalEvent(implant, use);
            handled = use.Handled;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(pickedUp, Is.True);
            Assert.That(handled, Is.False);
            Assert.That(SEntMan.EntityExists(implant), Is.True);
            Assert.That(SEntMan.HasComponent<ZeusElectricityImmunityComponent>(ipc), Is.False);
            Assert.That(Server.System<SharedHandsSystem>().IsHolding(ipc, implant), Is.True);
            if (SEntMan.TryGetComponent(ipc, out ImplantedComponent? implanted))
                Assert.That(implanted.ImplantContainer.ContainedEntities, Does.Not.Contain(implant));
        });
    }

    [Test]
    public async Task Immunity_BlocksElectrocution_UntilLastImplantRemoved()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid burst = default;
        EntityUid bolt = default;
        var immuneAfterInstall = false;
        var blockedWhileImplanted = false;
        var immuneAfterFirstRemoval = false;
        var immuneAfterLastRemoval = true;
        var shockedAfterLastRemoval = false;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            var implants = Server.System<SharedSubdermalImplantSystem>();
            burst = implants.AddImplant(user, "FishZeusLightningBurstImplant")!.Value;
            bolt = implants.AddImplant(user, "FishZeusLightningBoltImplant")!.Value;
        });

        await Server.WaitAssertion(() =>
        {
            immuneAfterInstall = SEntMan.HasComponent<ZeusElectricityImmunityComponent>(user);
        });

        await Server.WaitPost(() =>
        {
            blockedWhileImplanted = !Server.System<ElectrocutionSystem>()
                .TryDoElectrocution(user, null, 20, System.TimeSpan.FromSeconds(2), true);
            Server.System<SharedSubdermalImplantSystem>().ForceRemove(user, burst);
        });

        await Server.WaitAssertion(() =>
        {
            immuneAfterFirstRemoval = SEntMan.HasComponent<ZeusElectricityImmunityComponent>(user);
        });

        await Server.WaitPost(() =>
        {
            Server.System<SharedSubdermalImplantSystem>().ForceRemove(user, bolt);
        });

        await Server.WaitAssertion(() =>
        {
            immuneAfterLastRemoval = SEntMan.HasComponent<ZeusElectricityImmunityComponent>(user);
        });

        await Server.WaitPost(() =>
        {
            shockedAfterLastRemoval = Server.System<ElectrocutionSystem>()
                .TryDoElectrocution(user, null, 10, System.TimeSpan.FromSeconds(2), true);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(immuneAfterInstall, Is.True);
            Assert.That(blockedWhileImplanted, Is.True);
            Assert.That(immuneAfterFirstRemoval, Is.True);
            Assert.That(immuneAfterLastRemoval, Is.False);
            Assert.That(shockedAfterLastRemoval, Is.True);
        });
    }

    [Test]
    public async Task ZeusLightning_IgnoresInsulatedGloves()
    {
        var map = await Pair.CreateTestMap();
        EntityUid insulatedUser = default;
        EntityUid controlUser = default;
        EntityUid zeusLightning = default;
        EntityUid normalLightning = default;
        var zeusShocked = false;
        var normalShocked = true;
        var insulatedGlovesEquipped = false;
        var controlGlovesEquipped = false;
        float zeusShockDamage = 0f;

        await Server.WaitPost(() =>
        {
            insulatedUser = SSpawnAtPosition("MobHuman", map.GridCoords);
            controlUser = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(1f, 0f)));
            var glovesA = SSpawn("ClothingHandsGlovesColorYellow");
            var glovesB = SSpawn("ClothingHandsGlovesColorYellow");
            insulatedGlovesEquipped = Server.System<InventorySystem>().TryEquip(insulatedUser, glovesA, "gloves", force: true);
            controlGlovesEquipped = Server.System<InventorySystem>().TryEquip(controlUser, glovesB, "gloves", force: true);

            zeusLightning = SSpawnAtPosition("FishLightningZeus", map.GridCoords);
            normalLightning = SSpawnAtPosition("Lightning", map.GridCoords);
        });

        await Server.WaitPost(() =>
        {
            var electrocution = Server.System<ElectrocutionSystem>();
            zeusShocked = electrocution.TryDoElectrifiedAct(zeusLightning, insulatedUser);
            normalShocked = electrocution.TryDoElectrifiedAct(normalLightning, controlUser);
        });

        await Server.WaitAssertion(() =>
        {
            var damage = Server.System<DamageableSystem>().GetAllDamage(insulatedUser);
            zeusShockDamage = damage.DamageDict.TryGetValue("Shock", out var shock) ? shock.Float() : 0f;
            Assert.That(insulatedGlovesEquipped, Is.True);
            Assert.That(controlGlovesEquipped, Is.True);
            Assert.That(zeusShocked, Is.True);
            Assert.That(zeusShockDamage, Is.GreaterThan(0f));
            Assert.That(normalShocked, Is.False);
        });
    }

    [Test]
    public async Task Strike_HitsOccludingTarget_AndRejectsZeroDistance()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid wall = default;
        var hitWall = false;
        var zeroDistance = true;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            wall = SSpawnAtPosition("WallSolid", map.GridCoords.Offset(new System.Numerics.Vector2(1f, 0f)));
        });

        await Server.WaitPost(() =>
        {
            var zeus = Server.System<ZeusLightningSystem>();
            hitWall = zeus.TryStrikeAt(user, SEntMan.GetComponent<TransformComponent>(wall).Coordinates, wall, 8f);
            zeroDistance = zeus.TryStrikeAt(user, SEntMan.GetComponent<TransformComponent>(user).Coordinates, null, 8f);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(hitWall, Is.True);
            Assert.That(zeroDistance, Is.False);
        });
    }

    [Test]
    public async Task Burst_HitsZeroDistanceTarget()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid target = default;
        var burst = false;
        float shock = 0f;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            target = SSpawnAtPosition("MobHuman", map.GridCoords);
        });

        await Server.WaitPost(() =>
        {
            burst = Server.System<ZeusLightningSystem>().TryBurst(user);
        });

        await Server.WaitAssertion(() =>
        {
            var damage = Server.System<DamageableSystem>().GetAllDamage(target);
            shock = damage.DamageDict.TryGetValue("Shock", out var value) ? value.Float() : 0f;
            Assert.That(burst, Is.True);
            Assert.That(shock, Is.GreaterThan(0f));
        });
    }

    [Test]
    public async Task Strike_RejectsTargetBehindWall_EvenIfClickPointIsVisible()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid wall = default;
        EntityUid hidden = default;
        var hitHidden = true;

        await Server.WaitPost(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            wall = SSpawnAtPosition("WallSolid", map.GridCoords.Offset(new System.Numerics.Vector2(1f, 0f)));
            hidden = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(2f, 0f)));
        });

        await Server.WaitPost(() =>
        {
            // Точка клика совпадает с пользователем и видима, цель стоит за стеной.
            hitHidden = Server.System<ZeusLightningSystem>().TryStrikeAt(
                user,
                SEntMan.GetComponent<TransformComponent>(user).Coordinates,
                hidden,
                8f);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(wall), Is.True);
            Assert.That(hitHidden, Is.False);
        });
    }

    [Test]
    public async Task SithCoatDome_RefusesEmptyOrMissingCell()
    {
        var map = await Pair.CreateTestMap();
        EntityUid coat = default;
        EntityUid? cell = default;
        var enabledWithEmpty = true;
        var enabledWithoutCell = true;
        var enabledWithCharge = false;

        await Server.WaitPost(() =>
        {
            coat = SSpawnAtPosition("FishClothingOuterCoatEmpireSith", map.GridCoords);
            Server.System<ItemSlotsSystem>().TryGetSlot(coat, "cell_slot", out var slot);
            cell = slot?.Item;
        });

        await Server.WaitPost(() =>
        {
            if (cell is { } batteryUid && SEntMan.TryGetComponent(batteryUid, out BatteryComponent? battery))
                Server.System<SharedBatterySystem>().SetCharge((batteryUid, battery), 0f);

            var generator = SEntMan.GetComponent<EnergyDomeGeneratorComponent>(coat);
            enabledWithEmpty = Server.System<EnergyDomeSystem>()
                .AttemptToggle((coat, generator), true);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(enabledWithEmpty, Is.False);
            Assert.That(SEntMan.GetComponent<EnergyDomeGeneratorComponent>(coat).Enabled, Is.False);
        });

        await Server.WaitPost(() =>
        {
            if (cell is { } batteryUid)
                Server.System<ItemSlotsSystem>().TryEject(coat, "cell_slot", null, out _, excludeUserAudio: true);

            var generator = SEntMan.GetComponent<EnergyDomeGeneratorComponent>(coat);
            enabledWithoutCell = Server.System<EnergyDomeSystem>()
                .AttemptToggle((coat, generator), true);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(enabledWithoutCell, Is.False);
            Assert.That(SEntMan.GetComponent<EnergyDomeGeneratorComponent>(coat).Enabled, Is.False);
        });

        await Server.WaitPost(() =>
        {
            var fresh = SSpawn("PowerCellSyndicate");
            Server.System<ItemSlotsSystem>().TryInsert(coat, "cell_slot", fresh, null);
            var generator = SEntMan.GetComponent<EnergyDomeGeneratorComponent>(coat);
            enabledWithCharge = Server.System<EnergyDomeSystem>().AttemptToggle((coat, generator), true);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(enabledWithCharge, Is.True);
            Assert.That(SEntMan.GetComponent<EnergyDomeGeneratorComponent>(coat).Enabled, Is.True);
        });
    }
}
