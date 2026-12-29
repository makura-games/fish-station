using Content.IntegrationTests.Fixtures;
using Content.Server._Fish.NPC;
using Content.Server.NPC.HTN;
using Content.Shared._Fish.NPC;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Stacks;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.NPC;

[TestFixture]
public sealed class FishNpcBrainTests : GameTest
{
    private static readonly ProtoId<NpcFactionPrototype> NanotrasenFaction = "NanoTrasen";

    [Test]
    public async Task ExpeditionPirateKeepsHtnAndGetsSquadBrain()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Knife", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<HTNComponent>(pirate), Is.True, "Старый HTN должен остаться на сущности");
            Assert.That(entMan.TryGetComponent<FishNpcBrainComponent>(pirate, out var brain), Is.True);
            Assert.That(brain!.DisableHtn, Is.True);
            Assert.That(entMan.GetComponent<HTNComponent>(pirate).Enabled, Is.False, "Планировщик HTN выключается, пока работает мозг");
        });
    }

    [Test]
    public async Task MechFactionFollowsCurrentPilot()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid mech = default;
        EntityUid pilot = default;
        var entered = false;
        var left = false;

        await server.WaitPost(() =>
        {
            mech = entMan.SpawnEntity("MechRipley", testMap.GridCoords);
            pilot = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            server.System<NpcFactionSystem>().AddFaction(pilot, NanotrasenFaction);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<NpcFactionSystem>().IsMember(mech, NanotrasenFaction), Is.False,
                "Пустой мех не должен получать постоянную фракцию NanoTrasen");
        });

        await server.WaitPost(() =>
        {
            var vehicles = server.System<Content.Shared.Vehicle.Systems.VehicleSystem>();
            entered = entMan.TryGetComponent<Content.Shared.Vehicle.Components.VehicleComponent>(mech, out var vehicle) &&
                      vehicles.TrySetOperator((mech, vehicle), pilot);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entered, Is.True, "Пилот должен сесть в мех");
            Assert.That(server.System<NpcFactionSystem>().IsMember(mech, NanotrasenFaction), Is.True,
                "Фракция меха должна совпадать с фракцией текущего пилота");
        });

        await server.WaitPost(() =>
        {
            server.System<NpcFactionSystem>().RemoveFaction(pilot, NanotrasenFaction);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<NpcFactionSystem>().IsMember(mech, NanotrasenFaction), Is.False,
                "Смена фракций пилота должна сразу обновить фракции меха");
        });

        await server.WaitPost(() =>
        {
            server.System<NpcFactionSystem>().AddFaction(pilot, NanotrasenFaction);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<NpcFactionSystem>().IsMember(mech, NanotrasenFaction), Is.True,
                "Возврат фракции пилоту должен снова дать её меху до выхода");
        });

        await server.WaitPost(() =>
        {
            var vehicles = server.System<Content.Shared.Vehicle.Systems.VehicleSystem>();
            left = entMan.TryGetComponent<Content.Shared.Vehicle.Components.VehicleComponent>(mech, out var vehicle) &&
                   vehicles.TryRemoveOperator((mech, vehicle));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(left, Is.True);
            Assert.That(server.System<NpcFactionSystem>().IsMember(mech, NanotrasenFaction), Is.False,
                "После выхода пилота мех снова должен быть без фракции");
        });
    }

    [Test]
    public async Task RogueSiliconStorageKeepsSpecializedSlots()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid scrap = default;
        EntityUid viscerator = default;
        EntityUid drone = default;
        EntityUid rangedScrap = default;

        await server.WaitPost(() =>
        {
            scrap = entMan.SpawnEntity("MobRogueSiliconT1Scrap", testMap.GridCoords);
            viscerator = entMan.SpawnEntity("MobRogueSiliconT1Viscerator", testMap.GridCoords.Offset(new System.Numerics.Vector2(1f, 0f)));
            drone = entMan.SpawnEntity("MobRogueSiliconT1DroneLethals", testMap.GridCoords.Offset(new System.Numerics.Vector2(2f, 0f)));
            rangedScrap = entMan.SpawnEntity("MobRogueSiliconT1ScrapThrustersRanged", testMap.GridCoords.Offset(new System.Numerics.Vector2(3f, 0f)));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<FishNpcVirtualStorageComponent>(scrap).Slots, Is.Empty,
                "Ближний scrap не получает дым и бинт");
            Assert.That(entMan.GetComponent<FishNpcVirtualStorageComponent>(viscerator).Slots, Is.Empty,
                "Ближний висцератор не получает патроны базы");
            Assert.That(entMan.GetComponent<FishNpcVirtualStorageComponent>(drone).Slots, Has.Count.EqualTo(1));
            Assert.That(entMan.GetComponent<FishNpcVirtualStorageComponent>(drone).Slots[0].Kind, Is.EqualTo(FishNpcVirtualItemKind.Ammo),
                "Дрон получает только патроны");
            Assert.That(entMan.GetComponent<FishNpcVirtualStorageComponent>(rangedScrap).Slots, Has.Count.EqualTo(1));
            Assert.That(entMan.GetComponent<FishNpcVirtualStorageComponent>(rangedScrap).Slots[0].Kind, Is.EqualTo(FishNpcVirtualItemKind.Ammo),
                "Дальний scrap не наследует пустые слоты ближнего родителя");
        });
    }

    [Test]
    public async Task ComplexHostileAiCanClimbHolobarriers()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Pistol", testMap.GridCoords);
        });

        await server.WaitAssertion(() =>
        {
            var blackboard = entMan.GetComponent<HTNComponent>(pirate).Blackboard;
            Assert.That(blackboard.GetValueOrDefault<bool>("NavClimb", entMan), Is.True);
        });
    }

    [Test]
    public void SquadSizeRangeGrowsWithFactionCount()
    {
        FishNpcBrainSystem.GetSquadSizeRange(1, 0, out var minOne, out var maxOne);
        Assert.That(minOne, Is.EqualTo(1));
        Assert.That(maxOne, Is.EqualTo(1));

        FishNpcBrainSystem.GetSquadSizeRange(4, 0, out var minFour, out var maxFour);
        Assert.That(minFour, Is.EqualTo(2));
        Assert.That(maxFour, Is.GreaterThanOrEqualTo(minFour));
        Assert.That(maxFour, Is.LessThanOrEqualTo(4));

        FishNpcBrainSystem.GetSquadSizeRange(18, 0, out var minMany, out var maxMany);
        Assert.That(minMany, Is.EqualTo(3));
        Assert.That(maxMany, Is.EqualTo(8));
        Assert.That(maxMany, Is.GreaterThan(4), "При большой численности отряд может быть больше прежних четырёх");
    }

    [Test]
    public void FactionStylesMatchExpeditionFactions()
    {
        Assert.That(FishNpcBrainSystem.ClassifyFaction("Pirate"), Is.EqualTo(FishNpcFactionStyle.Pirate));
        Assert.That(FishNpcBrainSystem.ClassifyFaction("Soviet"), Is.EqualTo(FishNpcFactionStyle.Soviet));
        Assert.That(FishNpcBrainSystem.ClassifyFaction("SiliconsExpedition"), Is.EqualTo(FishNpcFactionStyle.Silicon));
    }

    [Test]
    public async Task ExpeditionNpcGetsVirtualStorageWithoutExtraLoot()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;
        EntityUid player = default;
        var inventoryBefore = 0;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Pistol", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<FishNpcVirtualStorageComponent>(pirate, out var storage), Is.True);
            Assert.That(storage!.Slots, Has.Count.EqualTo(3),
                "Рядовой пистолетный пират получает патроны, дым и бинт, без полного спецнабора");
            Assert.That(storage.Slots.Exists(slot => slot.Kind == FishNpcVirtualItemKind.Shield), Is.False);
            Assert.That(storage.Slots.Exists(slot => slot.Kind == FishNpcVirtualItemKind.Bola), Is.False);
            Assert.That(storage.Slots.Exists(slot => slot.Kind == FishNpcVirtualItemKind.Grenade), Is.False);
            foreach (var slot in storage.Slots)
                Assert.That(slot.Charges, Is.EqualTo(slot.MaxCharges));
        });

        await server.WaitPost(() =>
        {
            // Игрока ставим после проверки зарядов: иначе мозг сразу тратит гранату на близкую цель.
            player = entMan.SpawnEntity("MobHuman", testMap.GridCoords.Offset(new System.Numerics.Vector2(8f, 0f)));
        });

        await server.WaitAssertion(() =>
        {
            var inventory = server.System<InventorySystem>();
            inventoryBefore = CountGear(inventory, pirate);

            var virtualStorage = server.System<FishNpcVirtualStorageSystem>();
            Assert.That(virtualStorage.TryReadyItem(pirate, FishNpcVirtualItemKind.Medical, out var gauze), Is.True);
            Assert.That(entMan.HasComponent<FishNpcVirtualItemComponent>(gauze), Is.True);
            Assert.That(CountGear(inventory, pirate), Is.EqualTo(inventoryBefore),
                "Виртуальный предмет не должен попадать в инвентарь, который лутают игроки");

            var containers = server.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(gauze, out var container), Is.True);
            Assert.That(container!.ID, Is.EqualTo(FishNpcVirtualStorageComponent.ContainerId));

            var hands = server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(player, gauze), Is.False,
                "Игрок не должен подобрать виртуальный предмет NPC");
        });
    }

    [Test]
    public async Task VirtualStorageChargeRestoresGradually()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Knife", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        var medicalFound = false;
        await server.WaitPost(() =>
        {
            var storage = entMan.GetComponent<FishNpcVirtualStorageComponent>(pirate);
            var medical = storage.Slots.Find(slot => slot.Kind == FishNpcVirtualItemKind.Medical);
            medicalFound = medical != null;
            if (medical == null)
                return;

            medical.Charges = 0;
            medical.RechargeSeconds = 0.2f;
            medical.NextRecharge = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(medicalFound, Is.True);
        });

        await server.WaitRunTicks(20);

        await server.WaitAssertion(() =>
        {
            var storage = entMan.GetComponent<FishNpcVirtualStorageComponent>(pirate);
            var medical = storage.Slots.Find(slot => slot.Kind == FishNpcVirtualItemKind.Medical);
            Assert.That(medical!.Charges, Is.GreaterThan(0), "Виртуальный запас должен постепенно восстанавливаться");
        });
    }

    [Test]
    public async Task VirtualBolaSurvivesThrowUntilFlightEnds()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;
        EntityUid target = default;
        EntityUid bola = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT3Bola", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        var held = false;
        var thrown = false;
        await server.WaitPost(() =>
        {
            var storage = server.System<FishNpcVirtualStorageSystem>();
            held = storage.TryHoldItem(pirate, FishNpcVirtualItemKind.Bola, out bola);
            target = entMan.SpawnEntity("MobHuman", testMap.GridCoords.Offset(new System.Numerics.Vector2(2f, 0f)));
            thrown = held && storage.TryThrowHeldBola(pirate, bola, target);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(held, Is.True);
            Assert.That(thrown, Is.True);
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(bola), Is.True, "Бола должна долететь, а не удаляться в момент броска");
            var storage = entMan.GetComponent<FishNpcVirtualStorageComponent>(pirate);
            var slot = storage.Slots.Find(item => item.Kind == FishNpcVirtualItemKind.Bola);
            Assert.That(slot!.Charges, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task LastMedicalChargeKeepsGauzeDuringHeal()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;
        EntityUid gauze = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Medic", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        var medicalFound = false;
        var held = false;
        var spent = false;
        await server.WaitPost(() =>
        {
            var storageComp = entMan.GetComponent<FishNpcVirtualStorageComponent>(pirate);
            var medical = storageComp.Slots.Find(slot => slot.Kind == FishNpcVirtualItemKind.Medical);
            medicalFound = medical != null;
            if (medical == null)
                return;

            medical.Charges = 1;

            var storage = server.System<FishNpcVirtualStorageSystem>();
            held = storage.TryHoldItem(pirate, FishNpcVirtualItemKind.Medical, out gauze);
            spent = held && storage.TrySpend(pirate, FishNpcVirtualItemKind.Medical);

            // Пока идёт перевязка, мозг не должен убрать последний бинт из руки.
            var brain = entMan.GetComponent<FishNpcBrainComponent>(pirate);
            brain.HealBusyUntil = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime + TimeSpan.FromSeconds(5);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(medicalFound, Is.True);
            Assert.That(held, Is.True);
            Assert.That(spent, Is.True);
        });

        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(gauze), Is.True, "Последний бинт нельзя удалять до конца перевязки");
            Assert.That(server.System<SharedHandsSystem>().IsHolding(pirate, gauze), Is.True);
        });
    }

    [Test]
    public async Task PistolSquadDoesNotTurnGauzeCarriersIntoMedics()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        var pirates = new EntityUid[3];

        await server.WaitPost(() =>
        {
            pirates[0] = entMan.SpawnEntity("MobPirateT1Pistol", testMap.GridCoords);
            pirates[1] = entMan.SpawnEntity("MobPirateT1Pistol", testMap.GridCoords.Offset(new System.Numerics.Vector2(1f, 0f)));
            pirates[2] = entMan.SpawnEntity("MobPirateT1Pistol", testMap.GridCoords.Offset(new System.Numerics.Vector2(0f, 1f)));
        });

        // 45 тиков больше буфера PVS: клиент должен идти вместе с сервером, иначе enumerateAll видит пустое состояние игрока.
        await Pair.RunTicksSync(45);

        await server.WaitAssertion(() =>
        {
            var medics = 0;
            var leaders = 0;
            foreach (var pirate in pirates)
            {
                var brain = entMan.GetComponent<FishNpcBrainComponent>(pirate);
                Assert.That(brain.SquadId, Is.Not.EqualTo(0), "Пираты рядом должны собраться в отряд");
                if (brain.Role == FishNpcSquadRole.Medic)
                    medics++;
                if (brain.Role == FishNpcSquadRole.Leader)
                    leaders++;
            }

            Assert.That(leaders, Is.GreaterThanOrEqualTo(1));
            Assert.That(medics, Is.EqualTo(0), "Карманный бинт не делает стрелка медиком");
        });
    }

    [Test]
    public async Task VirtualShieldLeavesActiveHandFree()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;
        EntityUid shield = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT3Shield1984", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var storage = server.System<FishNpcVirtualStorageSystem>();
            var hands = server.System<SharedHandsSystem>();
            Assert.That(entMan.HasComponent<Content.Shared.Hands.Components.HandsComponent>(pirate), Is.True, "У пирата должны быть руки");
            Assert.That(storage.TryGetSlot(pirate, FishNpcVirtualItemKind.Shield, out var shieldSlot), Is.True);
            Assert.That(shieldSlot.Charges, Is.GreaterThan(0), "Заряд щита должен быть доступен");
            Assert.That(storage.TryReadyItem(pirate, FishNpcVirtualItemKind.Shield, out shield), Is.True, "Щит должен создаваться в скрытом контейнере");
            Assert.That(storage.TryHoldItem(pirate, FishNpcVirtualItemKind.Shield, out shield), Is.True);
            Assert.That(hands.IsHolding(pirate, shield), Is.True);
            Assert.That(hands.GetActiveItem(pirate), Is.Not.EqualTo(shield),
                "Щит должен быть во второй руке, чтобы активная рука оставалась свободной для мили");
        });
    }

    [Test]
    public async Task KnifeGrenadeGunDoesNotLockReloadMode()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Knife", testMap.GridCoords);
            var ammo = entMan.GetComponent<BasicEntityAmmoProviderComponent>(pirate);
            ammo.Count = 0;
        });

        await server.WaitRunTicks(20);

        await server.WaitAssertion(() =>
        {
            var brain = entMan.GetComponent<FishNpcBrainComponent>(pirate);
            Assert.That(brain.Mode, Is.Not.EqualTo(FishNpcMode.Reload),
                "Пустой гранатомётный заряд ножевого пирата не должен запирать его в перезарядке");
        });
    }

    [Test]
    public async Task WoundedPirateKeepsSquadRole()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;
        EntityUid enemy = default;
        var roleBefore = FishNpcSquadRole.Rifleman;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Knife", testMap.GridCoords);
            enemy = entMan.SpawnEntity("MobHuman", testMap.GridCoords.Offset(new System.Numerics.Vector2(3f, 0f)));
        });

        await server.WaitRunTicks(40);

        await server.WaitPost(() =>
        {
            var brain = entMan.GetComponent<FishNpcBrainComponent>(pirate);
            roleBefore = brain.Role;
            var damage = server.System<DamageableSystem>();
            // Броня и повторное использование сервера срезают часть урона, поэтому добираем порог отхода.
            for (var i = 0; i < 8 && damage.GetTotalDamage(pirate) < FixedPoint2.New(100); i++)
            {
                damage.TryChangeDamage(pirate, new DamageSpecifier
                {
                    DamageDict = { ["Blunt"] = FixedPoint2.New(20) },
                }, ignoreResistances: true, origin: enemy);
            }

            brain.ThreatCoordinates = entMan.GetComponent<TransformComponent>(enemy).Coordinates;
            brain.LastAttacker = enemy;
            brain.LastAttackerAt = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
        });

        await server.WaitRunTicks(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MobStateSystem>().IsAlive(pirate), Is.True);
            Assert.That(server.System<DamageableSystem>().GetTotalDamage(pirate), Is.GreaterThanOrEqualTo(FixedPoint2.New(100)));
            var brain = entMan.GetComponent<FishNpcBrainComponent>(pirate);
            Assert.That(brain.Role, Is.EqualTo(roleBefore), "Ранение не должно навсегда менять роль бойца");
            Assert.That(brain.Mode, Is.EqualTo(FishNpcMode.RetreatRegen), "Раненый боец должен отойти на восстановление");
        });
    }

    [Test]
    public async Task DeadSquadMemberLosesSquadId()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid first = default;
        EntityUid second = default;

        await server.WaitPost(() =>
        {
            first = entMan.SpawnEntity("MobPirateT1Knife", testMap.GridCoords);
            second = entMan.SpawnEntity("MobPirateT1Knife", testMap.GridCoords.Offset(new System.Numerics.Vector2(1f, 0f)));
        });

        await server.WaitRunTicks(40);

        var squadBeforeDeath = 0;
        await server.WaitPost(() =>
        {
            squadBeforeDeath = entMan.GetComponent<FishNpcBrainComponent>(first).SquadId;
            server.System<MobStateSystem>().ChangeMobState(first, MobState.Dead);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(squadBeforeDeath, Is.Not.EqualTo(0));
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<FishNpcBrainComponent>(first).SquadId, Is.EqualTo(0),
                "Мёртвый боец должен потерять SquadId, иначе после подъёма он не вернётся в отряд");
            Assert.That(entMan.GetComponent<FishNpcBrainComponent>(second).SquadId, Is.Not.EqualTo(0));
        });
    }

    [Test]
    public async Task PocketGauzeStaysFiniteWhenPlayerLootsIt()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();
        EntityUid pirate = default;
        EntityUid player = default;
        EntityUid patient = default;
        EntityUid gauze = default;

        await server.WaitPost(() =>
        {
            pirate = entMan.SpawnEntity("MobPirateT1Pistol", testMap.GridCoords);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var inventory = server.System<InventorySystem>();
            var stacks = server.System<SharedStackSystem>();
            Assert.That(inventory.TryGetSlotEntity(pirate, "pocket1", out var pocketGauze), Is.True,
                "У пистолетного пирата в кармане должен быть стартовый бинт");
            gauze = pocketGauze!.Value;
            Assert.That(entMan.GetComponent<MetaDataComponent>(gauze).EntityPrototype?.ID, Is.EqualTo("Gauze1"));
            Assert.That(stacks.GetCount(gauze), Is.EqualTo(1), "Карманный Gauze1 должен быть стопкой из одного бинта");
            Assert.That(entMan.HasComponent<FishNpcVirtualItemComponent>(gauze), Is.False,
                "Карманный бинт не должен становиться виртуальным предметом");
        });

        await server.WaitPost(() =>
        {
            server.System<MobStateSystem>().ChangeMobState(pirate, MobState.Dead);
        });

        await server.WaitRunTicks(5);

        var unequipped = false;
        var pickedUp = false;
        var medicalSlotFound = false;

        await server.WaitPost(() =>
        {
            // После смерти пират получает Strippable, и игрок может снять карман.
            player = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            patient = entMan.SpawnEntity("MobHuman", testMap.GridCoords.Offset(new System.Numerics.Vector2(1f, 0f)));
            var inventory = server.System<InventorySystem>();
            unequipped = inventory.TryUnequip(player, pirate, "pocket1", out var removed, silent: true);
            if (unequipped && removed != null)
            {
                gauze = removed.Value;
                pickedUp = server.System<SharedHandsSystem>().TryPickupAnyHand(player, gauze);
            }
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(unequipped, Is.True, "Игрок должен суметь снять карманный бинт с мёртвого пирата");
            Assert.That(pickedUp, Is.True);
        });

        await server.WaitPost(() =>
        {
            var storage = entMan.GetComponent<FishNpcVirtualStorageComponent>(pirate);
            var medical = storage.Slots.Find(slot => slot.Kind == FishNpcVirtualItemKind.Medical);
            medicalSlotFound = medical != null;
            if (medical == null)
                return;

            medical.Charges = 0;
            medical.RechargeSeconds = 0.2f;
            medical.NextRecharge = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(medicalSlotFound, Is.True);
        });

        await server.WaitRunTicks(20);

        await server.WaitAssertion(() =>
        {
            var inventory = server.System<InventorySystem>();
            var stacks = server.System<SharedStackSystem>();
            var storage = entMan.GetComponent<FishNpcVirtualStorageComponent>(pirate);
            var medical = storage.Slots.Find(slot => slot.Kind == FishNpcVirtualItemKind.Medical);

            Assert.That(inventory.TryGetSlotEntity(pirate, "pocket1", out _), Is.False,
                "Восстановление виртуального запаса не должно класть новый бинт в карман");
            Assert.That(entMan.EntityExists(gauze), Is.True);
            Assert.That(stacks.GetCount(gauze), Is.EqualTo(1),
                "Снятый с трупа бинт должен остаться конечной стопкой из одного использования");
            Assert.That(entMan.HasComponent<FishNpcVirtualItemComponent>(gauze), Is.False);
            Assert.That(medical!.Charges, Is.GreaterThan(0), "Виртуальный медицинский запас должен восстанавливаться отдельно от кармана");
        });

        var healStarted = false;
        await server.WaitPost(() =>
        {
            server.System<DamageableSystem>().TryChangeDamage(patient, new DamageSpecifier
            {
                DamageDict = { ["Slash"] = FixedPoint2.New(20) },
            }, ignoreResistances: true, origin: player);

            healStarted = server.System<SharedInteractionSystem>().InteractUsing(
                player,
                gauze,
                patient,
                entMan.GetComponent<TransformComponent>(patient).Coordinates,
                checkCanInteract: false,
                checkCanUse: false);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(healStarted, Is.True, "Игрок должен начать перевязку снятым бинтом");
        });

        // Обычная перевязка бинтом занимает около трёх секунд.
        for (var i = 0; i < 12; i++)
        {
            var gauzeLeft = false;
            await server.WaitAssertion(() =>
            {
                gauzeLeft = entMan.EntityExists(gauze) && server.System<SharedStackSystem>().GetCount(gauze) > 0;
            });

            if (!gauzeLeft)
                break;

            await server.WaitRunTicks(30);
        }

        await server.WaitAssertion(() =>
        {
            var inventory = server.System<InventorySystem>();
            Assert.That(entMan.EntityExists(gauze) && server.System<SharedStackSystem>().GetCount(gauze) > 0, Is.False,
                "После одного применения снятый карманный бинт должен закончиться");
            Assert.That(inventory.TryGetSlotEntity(pirate, "pocket1", out _), Is.False,
                "После лута карман не должен снова наполниться бинтом");
        });
    }

    private static int CountGear(InventorySystem inventory, EntityUid uid)
    {
        var count = 0;
        foreach (var _ in inventory.GetHandOrInventoryEntities(uid))
            count++;
        return count;
    }
}
