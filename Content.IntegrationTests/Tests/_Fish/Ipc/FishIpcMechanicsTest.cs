#nullable enable
using System.Linq;
using Content.Server._Fish.Ipc;
using Content.Server._Sunrise.Misc.ShiftedAsciiTableAccent;
using Content.Server._Sunrise.Misc.TimedRemoveComponents;
using Content.Server._Sunrise.Research.Artifact.Effects.AddComponentsInRadius;
using Content.Server.Humanoid.Systems;
using Content.Shared._Fish.Ipc;
using Content.Shared._Fish.Ipc.Modules;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.Electrocution;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.HealthExaminable;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Lock;
using Content.Shared.Medical;
using Content.Shared.Medical.Healing;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Overlays;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Content.Shared.Speech;
using Content.Shared.StatusEffectNew;
using Content.Shared.Wires;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Ipc;

/// <summary>
/// Батарея, зарядка, ремонт инструментами, EMP, шок, крит-урон, перезапуск, панель.
/// </summary>
[TestFixture]
public sealed class FishIpcMechanicsTest : FishIpcGameTest
{
    private static readonly ProtoId<SpeciesPrototype> IpcSpecies = "Ipc";
    private static readonly ProtoId<DamageGroupPrototype> StructuralDamageGroup = "Structural";
    private static readonly ProtoId<DamageTypePrototype> StructuralDamageType = "Structural";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: FishIpcTestDrinkSource
  components:
  - type: Battery
    maxCharge: 100000
    startingCharge: 100000
  - type: FishBatteryDrinkerSource
";

    [Test]
    public async Task MindedChassis_DrainsCell_ZeroChargePowersDown_RechargePowersUp()
    {
        EntityUid ipc = default;
        float charged = 0;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
            var mind = Server.System<SharedMindSystem>().CreateMind(null, "ipc-drain");
            Server.System<SharedMindSystem>().TransferTo(mind.Owner, ipc, createGhost: false, mind: mind.Comp);
            charged = CellCharge(ipc);
        });

        // Расход шасси копится посекундно, плюс системный аккумулятор переживает recycle пары.
        // За 2 с второй тик расхода иногда не успевает, поэтому ждём до 4 с.
        var drained = false;
        for (var i = 0; i < 8; i++)
        {
            await RunSeconds(0.5f);
            await Server.WaitAssertion(() =>
            {
                drained = CellCharge(ipc) < charged - 1.5f;
            });
            if (drained)
                break;
        }

        await Server.WaitAssertion(() =>
        {
            var charge = CellCharge(ipc);
            Assert.That(charge, Is.LessThan(charged - 1.5f), $"charge={charge} charged={charged}");
            Assert.That(SComp<FishIpcComponent>(ipc).PowerDown, Is.False);
        });

        await Server.WaitPost(() => SetCellCharge(ipc, 0f));

        var poweredDown = false;
        for (var i = 0; i < 4; i++)
        {
            await RunSeconds(0.5f);
            await Server.WaitAssertion(() =>
            {
                poweredDown = SComp<FishIpcComponent>(ipc).PowerDown;
            });
            if (poweredDown)
                break;
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FishIpcComponent>(ipc).PowerDown, Is.True);
            Assert.That(SEntMan.HasComponent<ActiveRadioComponent>(ipc), Is.False);
        });

        await Server.WaitPost(() => SetCellCharge(ipc, 720f));

        var poweredUp = false;
        for (var i = 0; i < 4; i++)
        {
            await RunSeconds(0.5f);
            await Server.WaitAssertion(() =>
            {
                poweredUp = !SComp<FishIpcComponent>(ipc).PowerDown
                    && SEntMan.HasComponent<ActiveRadioComponent>(ipc);
            });
            if (poweredUp)
                break;
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FishIpcComponent>(ipc).PowerDown, Is.False);
            Assert.That(SEntMan.HasComponent<ActiveRadioComponent>(ipc), Is.True);
        });
    }

    [Test]
    public async Task Welding_UnlitRejects_SelfHealIsSlowerThanOther()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid welder = default;
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            welder = SSpawnAtPosition("Welder", map.GridCoords);
            Hurt(ipc, "Blunt", 40);

            var weldable = SComp<FishWeldingHealingComponent>(welder);
            var weld = Server.System<SharedFishWeldingHealableSystem>();
            Assert.That(weld.TryStartWeld((welder, weldable), ipc, ipc), Is.EqualTo(FishWeldResult.Rejected));

            Assert.That(Server.System<ItemToggleSystem>().TrySetActive(welder, true, ipc, predicted: false, showPopup: false), Is.True);
            Assert.That(Server.System<SharedHandsSystem>().TryForcePickupAnyHand(ipc, welder, checkActionBlocker: false), Is.True);
            Assert.That(weld.TryStartWeld((welder, weldable), ipc, ipc), Is.EqualTo(FishWeldResult.Started));
            // 40/100 урона при макс. штрафе ×3 → 1 + 0.4 * 2 = 1.8 с.
            Assert.That(ActiveDelay(ipc), Is.EqualTo(TimeSpan.FromSeconds(1.8)).Within(TimeSpan.FromMilliseconds(50)));
        });

        await RunSeconds(2.4f);

        await Server.WaitAssertion(() =>
        {
            // Самосварка 1.8 с, за 2.4 с успевает один проход: 40 − 3.34.
            Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(36.66f).Within(0.08f));
        });

        await Server.WaitPost(() =>
        {
            var weld = Server.System<SharedFishWeldingHealableSystem>();
            var weldable = SComp<FishWeldingHealingComponent>(welder);
            Server.System<SharedHandsSystem>().TryForcePickupAnyHand(human, welder, checkActionBlocker: false);
            Assert.That(weld.TryStartWeld((welder, weldable), human, ipc), Is.EqualTo(FishWeldResult.Started));
            Assert.That(ActiveDelay(human), Is.EqualTo(TimeSpan.FromSeconds(1)).Within(TimeSpan.FromMilliseconds(50)));

            // Проверка потолка ×3 (как у органиков) при 90 урона: сварка 2.8 с, нанопаста 5.6 с.
            var critTestIpc = SSpawnAtPosition("MobIpc", map.GridCoords);
            Hurt(critTestIpc, "Blunt", 90);
            var welder2 = SSpawnAtPosition("Welder", map.GridCoords);
            Assert.That(Server.System<ItemToggleSystem>().TrySetActive(welder2, true, critTestIpc, predicted: false, showPopup: false), Is.True);
            Assert.That(Server.System<SharedHandsSystem>().TryForcePickupAnyHand(critTestIpc, welder2, checkActionBlocker: false), Is.True);
            Assert.That(weld.TryStartWeld((welder2, SComp<FishWeldingHealingComponent>(welder2)), critTestIpc, critTestIpc), Is.EqualTo(FishWeldResult.Started));
            Assert.That(ActiveDelay(critTestIpc), Is.EqualTo(TimeSpan.FromSeconds(2.8)).Within(TimeSpan.FromMilliseconds(50)));

            var selfPasteIpc = SSpawnAtPosition("MobIpc", map.GridCoords);
            Hurt(selfPasteIpc, "Blunt", 90);
            var paste = SSpawn("Nanopaste1");
            Assert.That(Server.System<SharedHandsSystem>().TryForcePickupAnyHand(selfPasteIpc, paste, checkActionBlocker: false), Is.True);
            var coords = SComp<TransformComponent>(selfPasteIpc).Coordinates;
            var ev = new AfterInteractEvent(selfPasteIpc, paste, selfPasteIpc, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(paste, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(ActiveDelay(selfPasteIpc), Is.EqualTo(TimeSpan.FromSeconds(5.6)).Within(TimeSpan.FromMilliseconds(50)));
        });
    }

    [Test]
    public async Task CableSkipsBrute_NanopasteHealsIt_BrutepackDoesNot()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            Hurt(ipc, "Blunt", 20);
            Hurt(ipc, "Heat", 20);
            // Катушка ещё и кладёт провод по клику. Лечение гоняем тем же do-after, что HealingSystem.
            StartHealingDoAfter(human, ipc, "CableApcStack1");
        });

        await RunSeconds(0.4f);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Damage(ipc, "Heat"), Is.LessThan(15f));
                Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(20f));
            });
        });

        await Server.WaitPost(() => StartHealingDoAfter(human, ipc, "Nanopaste1"));
        await RunSeconds(0.4f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(ipc, "Blunt"), Is.LessThan(11f));
        });

        float blunt = 0;
        await Server.WaitPost(() =>
        {
            blunt = Damage(ipc, "Blunt");
            var pack = SSpawn("Brutepack1");
            var coords = SEntMan.GetComponent<TransformComponent>(ipc).Coordinates;
            var ev = new AfterInteractEvent(human, pack, ipc, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(pack, ev);
            Assert.That(ev.Handled, Is.False);
        });

        await RunSeconds(0.4f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(blunt));
        });
    }

    [Test]
    public async Task Nanopaste_HealsRadiationAndCellular_OnIpc()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            Hurt(ipc, "Radiation", 10);
            Hurt(ipc, "Cellular", 5);
            StartHealingDoAfter(human, ipc, "Nanopaste1");
        });

        await RunSeconds(0.4f);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Damage(ipc, "Radiation"), Is.EqualTo(5f).Within(0.05f));
                Assert.That(Damage(ipc, "Cellular"), Is.EqualTo(4f).Within(0.05f));
            });
        });
    }

    [Test]
    public async Task Structural_IsTrackedAndDisplayed_RepairedByNanopasteAndWelder()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid borg = default;
        EntityUid human = default;
        EntityUid welder = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            borg = SSpawnAtPosition("BorgChassisGeneric", map.GridCoords);
            var mech = SSpawnAtPosition("MechRipley", map.GridCoords);
            human = SSpawnAtPosition("MobHuman", map.GridCoords);
            welder = SSpawnAtPosition("Welder", map.GridCoords);

            Assert.That(SProtoMan.TryIndex(StructuralDamageGroup, out var group), Is.True);
            Assert.That(group!.DamageTypes, Does.Contain(StructuralDamageType));

            Hurt(ipc, "Structural", 20);
            Hurt(borg, "Structural", 20);
            Hurt(mech, "Structural", 20);

            var damageable = Server.System<DamageableSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(Damage(ipc, "Structural"), Is.EqualTo(20f));
                Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(0f));
                Assert.That(Damage(borg, "Structural"), Is.EqualTo(20f));
                Assert.That(Damage(borg, "Blunt"), Is.EqualTo(0f));
                Assert.That(damageable.GetDamagePerGroup(ipc)[StructuralDamageGroup], Is.EqualTo(FixedPoint2.New(20)));
                Assert.That(damageable.GetDamagePerGroup(borg)[StructuralDamageGroup], Is.EqualTo(FixedPoint2.New(20)));
            });

            var healthExamine = Server.System<HealthExaminableSystem>();
            var loc = Server.ResolveDependency<ILocalizationManager>();
            foreach (var ent in new[] { ipc, borg, mech })
            {
                var markup = healthExamine.CreateMarkup(ent, SComp<HealthExaminableComponent>(ent), SComp<DamageableComponent>(ent));
                Assert.That(markup.ToMarkup(), Is.Not.EqualTo(loc.GetString("health-examinable-silicon-none")));
            }

            StartHealingDoAfter(human, ipc, "Nanopaste1");
            StartHealingDoAfter(human, borg, "Nanopaste1");
        });

        await RunSeconds(0.4f);

        await Server.WaitPost(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Damage(ipc, "Structural"), Is.EqualTo(15f).Within(0.05f));
                Assert.That(Damage(borg, "Structural"), Is.EqualTo(15f).Within(0.05f));
            });

            Assert.That(Server.System<ItemToggleSystem>().TrySetActive(welder, true, human, predicted: false, showPopup: false), Is.True);
            Assert.That(Server.System<SharedHandsSystem>().TryForcePickupAnyHand(human, welder, checkActionBlocker: false), Is.True);
            var weld = Server.System<SharedFishWeldingHealableSystem>();
            Assert.That(weld.TryStartWeld((welder, SComp<FishWeldingHealingComponent>(welder)), human, ipc), Is.EqualTo(FishWeldResult.Started));
        });

        await RunSeconds(1.3f);

        await Server.WaitAssertion(() =>
        {
            // 15 − 1.67 (половина от 3.34 Blunt) = 13.33
            Assert.That(Damage(ipc, "Structural"), Is.EqualTo(13.33f).Within(0.08f));
        });
    }

    [Test]
    public async Task Ipc_IsBlindable_FlashedWorks_NanopasteHealsEyeDamage_VisorsShowIpc()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            human = SSpawnAtPosition("MobHuman", map.GridCoords);

            Assert.That(SEntMan.HasComponent<BlindableComponent>(ipc), Is.True);

            Server.System<SharedFlashSystem>().Flash(ipc, human, null, TimeSpan.FromSeconds(2), 0.8f, false);
            Assert.That(Server.System<StatusEffectsSystem>().HasEffectComp<FlashedStatusEffectComponent>(ipc), Is.True);

            Server.System<BlindableSystem>().AdjustEyeDamage(ipc, 2);
            Assert.That(SComp<BlindableComponent>(ipc).EyeDamage, Is.EqualTo(2));

            foreach (var visorProto in new[]
                     {
                         "ClothingEyesHudDiagnostic",
                         "ClothingEyesHudSyndicateMech",
                         "ClothingEyesHudDiagnosticERT",
                     })
            {
                var visor = SSpawn(visorProto);
                Assert.That(
                    SComp<ShowHealthBarsComponent>(visor).DamageContainers.Any(c => c.Id == "Ipc"),
                    Is.True,
                    visorProto);
            }

            StartHealingDoAfter(human, ipc, "Nanopaste1");
        });

        await RunSeconds(0.4f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<BlindableComponent>(ipc).EyeDamage, Is.EqualTo(1), "одно применение снимает 1 единицу повреждения глаз");
        });
    }

    [Test]
    public async Task Nanopaste_AfterInteract_OnlyEyeDamage_StartsDoAfterAndHeals()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            human = SSpawnAtPosition("MobHuman", map.GridCoords);

            Server.System<BlindableSystem>().AdjustEyeDamage(ipc, 2);
            Assert.That(SComp<BlindableComponent>(ipc).EyeDamage, Is.GreaterThan(SComp<BlindableComponent>(ipc).MinDamage));

            var paste = SSpawn("Nanopaste1");
            Assert.That(Server.System<SharedHandsSystem>().TryForcePickupAnyHand(human, paste, checkActionBlocker: false), Is.True);

            var coords = SComp<TransformComponent>(ipc).Coordinates;
            var ev = new AfterInteractEvent(human, paste, ipc, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(paste, ev);

            Assert.That(ev.Handled, Is.True);
            Assert.That(ActiveDelay(human), Is.GreaterThan(TimeSpan.Zero));
        });

        await RunSeconds(2.2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<BlindableComponent>(ipc).EyeDamage, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task EmpScreen_GrantsImmunity_DrainsQuarterBattery_AndLowersShockToOne()
    {
        var map = await Pair.CreateTestMap();
        EntityUid bare = default;
        EntityUid screened = default;
        EntityUid looseCell = default;
        float beforeCharge = 0;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            bare = SSpawnAtPosition("MobIpc", map.GridCoords);
            screened = SSpawnAtPosition("MobIpc", map.GridCoords);
            looseCell = SSpawnAtPosition("PowerCellMedium", map.GridCoords);
            InstallModule(screened, "FishIpcModuleEmpScreen");
            SetCellCharge(screened, 600f);
            Server.System<SharedBatterySystem>().SetCharge(looseCell, 600f);
            beforeCharge = CellCharge(screened);

            Server.System<SharedEmpSystem>().EmpPulse(map.MapCoords, 2f, 10_000f, TimeSpan.FromSeconds(2));
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(bare), Is.True);
                Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(screened), Is.False);
                Assert.That(Damage(bare, "Heat"), Is.GreaterThan(1f));
                Assert.That(Damage(screened, "Heat"), Is.EqualTo(0f));
                Assert.That(Damage(screened, "Shock"), Is.EqualTo(0f));
                Assert.That(CellCharge(screened), Is.EqualTo(beforeCharge * 0.75f).Within(0.05f));
                Assert.That(Server.System<SharedBatterySystem>().GetCharge(looseCell).Charge, Is.EqualTo(0f));
            });
        });

        // Пока экран активен — модификатор Shock = 1.0 вместо 3.0.
        await Server.WaitPost(() =>
        {
            Hurt(screened, "Shock", 10, ignoreResistances: false);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(screened, "Shock"), Is.EqualTo(10f).Within(0.05f));
        });

        // При потере питания экран выключается и Shock снова 3.0.
        await Server.WaitPost(() => SetCellCharge(screened, 0f));
        await RunSeconds(0.5f);

        await Server.WaitPost(() =>
        {
            Hurt(screened, "Shock", 10, ignoreResistances: false);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(screened, "Shock"), Is.EqualTo(40f).Within(0.05f));
        });
    }

    [Test]
    public async Task ColdDamage_IsDisabledOnIpc()
    {
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            Hurt(ipc, "Cold", 20, ignoreResistances: false);
            InstallModule(ipc, "FishIpcModuleEmpScreen");
            Hurt(ipc, "Cold", 20, ignoreResistances: false);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Damage(ipc, "Cold"), Is.EqualTo(0f));
                Assert.That(SComp<Content.Shared.Temperature.Components.TemperatureDamageComponent>(ipc).ColdDamage.Empty, Is.True);
            });
        });
    }

    [Test]
    public async Task Shock_AddsBatteryCharge()
    {
        EntityUid ipc = default;
        float before = 0;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
            SetCellCharge(ipc, 100f);
            before = CellCharge(ipc);
            var ev = new ElectrocutedEvent(ipc, null, 1f);
            SEntMan.EventBus.RaiseLocalEvent(ipc, ev);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(CellCharge(ipc), Is.GreaterThan(before + 30f));
        });
    }

    [Test]
    public async Task ShockDamage_HasThreeTimesMultiplier()
    {
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            Hurt(ipc, "Shock", 10, ignoreResistances: false);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(ipc, "Shock"), Is.EqualTo(30f).Within(0.05f));
        });
    }

    [Test]
    public async Task CritBrute_TicksOnlyWhileCritical()
    {
        EntityUid ipc = default;
        float alive = 0;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            Hurt(ipc, "Blunt", 20);
            alive = Damage(ipc, "Blunt");
        });

        await RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(alive));
        });

        await Server.WaitPost(() => Hurt(ipc, "Blunt", 90));
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            // До 25 с пачка не выходит: ни 0.01, ни единицы.
            Assert.That(Damage(ipc, "Blunt"), Is.EqualTo(110f));
            Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Critical));
        });

        await RunSeconds(20);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Critical));
            Assert.That(Damage(ipc, "Blunt") - 110f, Is.EqualTo(10f).Within(0.02f));
        });
    }

    [Test]
    public async Task Reboot_RevivesBelowCrit_FailsAbove()
    {
        EntityUid ipc = default;
        EntityUid medic = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawn("MobIpc");
            medic = SSpawn("MobHuman");
            Hurt(ipc, "Blunt", 220);
            Assert.That(StartReboot(medic, ipc), Is.True);
        });

        await RunSeconds(0.3f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Dead));
        });

        await Server.WaitPost(() =>
        {
            Server.System<DamageableSystem>().ClearAllDamage(ipc);
            Hurt(ipc, "Blunt", 40);
            Server.System<MobStateSystem>().ChangeMobState(ipc, MobState.Dead);
            Assert.That(StartReboot(medic, ipc), Is.True);
        });

        await RunSeconds(0.3f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Alive));
        });
    }

    [Test]
    public async Task BorgCharger_RaisesCellCharge()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        float before = 0;

        await Server.WaitPost(() =>
        {
            var charger = SSpawnAtPosition("BorgCharger", map.GridCoords);
            SComp<ChargerComponent>(charger).Portable = true;
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            SetCellCharge(ipc, 100f);
            before = CellCharge(ipc);
            var container = Server.System<SharedContainerSystem>().GetContainer(charger, "entity_storage");
            Assert.That(Server.System<SharedContainerSystem>().Insert(ipc, container), Is.True);
        });

        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CellCharge(ipc), Is.GreaterThan(before + 40f));
        });
    }

    [Test]
    public async Task ApcDrink_AddsCharge_AdapterShortensDelay()
    {
        EntityUid ipc = default;
        EntityUid source = default;
        float before = 0;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
            source = SSpawn("FishIpcTestDrinkSource");
            SetCellCharge(ipc, 100f);
            before = CellCharge(ipc);
            var speed = SComp<FishBatteryDrinkerComponent>(ipc).DrinkSpeed;
            InstallModule(ipc, "FishIpcModuleApcAdapter");
            Assert.That(SComp<FishBatteryDrinkerComponent>(ipc).DrinkSpeed, Is.EqualTo(speed * 0.55f).Within(0.001f));

            Assert.That(Server.System<SharedDoAfterSystem>().TryStartDoAfter(new DoAfterArgs(
                SEntMan,
                ipc,
                0.05f,
                new FishBatteryDrinkerDoAfterEvent(),
                eventTarget: ipc,
                target: source)
            {
                NeedHand = false,
                BreakOnMove = false,
                BreakOnDamage = false,
            }), Is.True);
        });

        await RunSeconds(0.4f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CellCharge(ipc), Is.GreaterThan(before + 30f));
        });
    }

    [Test]
    public async Task ClosedPanelAndLock_BlockModuleInstall()
    {
        EntityUid ipc = default;
        EntityUid module = default;
        var closedBlocked = false;
        var openInserted = false;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
            Server.System<LockSystem>().Unlock(ipc, ipc);
            module = SSpawn("FishIpcModuleWireInterface");
            var coords = SEntMan.GetComponent<TransformComponent>(ipc).Coordinates;
            var blocked = new AfterInteractUsingEvent(ipc, module, ipc, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(ipc, blocked);
            closedBlocked = blocked.Handled && !SComp<FishIpcModuleComponent>(module).Installed;

            var panel = SComp<WiresPanelComponent>(ipc);
            Assert.That(Server.System<SharedWiresSystem>().TogglePanel(ipc, panel, true), Is.True);
            Assert.That(panel.Open, Is.True);
            var opened = new AfterInteractUsingEvent(ipc, module, ipc, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(ipc, opened);
            openInserted = SComp<FishIpcModuleComponent>(module).Installed;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(closedBlocked, Is.True);
                Assert.That(openInserted, Is.True);
            });
        });
    }

    [Test]
    public async Task Ipc_DoesNotSleep()
    {
        EntityUid ipc = default;
        var cancelled = false;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
            var ev = new TryingToSleepEvent(ipc);
            SEntMan.EventBus.RaiseLocalEvent(ipc, ref ev);
            cancelled = ev.Cancelled;
        });

        await Server.WaitAssertion(() => Assert.That(cancelled, Is.True));
    }

    [Test]
    public async Task AnomalyAccent_WithTwoSecondTimer_RemovesFromIpc()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            var effect = SSpawnAtPosition("SunriseEffectShiftedAsciiTableAccent", map.GridCoords);
            var addComp = SComp<AddComponentsInRadiusComponent>(effect);
            var timedEntry = (TimedRemoveComponentsComponent) addComp.Components["TimedRemoveComponents"].Component;
            timedEntry.RemoveAfter = TimeSpan.FromSeconds(2);

            var artifactComp = SEntMan.EnsureComponent<XenoArtifactComponent>(effect);
            var nodeComp = SEntMan.EnsureComponent<XenoArtifactNodeComponent>(effect);
            var ev = new XenoArtifactNodeActivatedEvent(
                (effect, artifactComp),
                (effect, nodeComp),
                null,
                null,
                SComp<TransformComponent>(effect).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(effect, ref ev);

            Assert.That(SEntMan.HasComponent<AnomalyAccentComponent>(ipc), Is.True);
            Assert.That(SEntMan.HasComponent<TimedRemoveComponentsComponent>(ipc), Is.True);
        });

        await RunSeconds(2.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<AnomalyAccentComponent>(ipc), Is.False, "AnomalyAccent должен сняться с КПБ через 2 с");
                Assert.That(SEntMan.HasComponent<TimedRemoveComponentsComponent>(ipc), Is.False);

                var accentEv = new AccentGetEvent(ipc, "Hello world");
                SEntMan.EventBus.RaiseLocalEvent(ipc, ref accentEv);
                Assert.That(accentEv.Message, Is.EqualTo("Hello world"));
            });
        });
    }

    [Test]
    public async Task Ipc_IsExcludedFromRandomSpeciesAndGhostRoles()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var ipcProto = SProtoMan.Index(IpcSpecies);
            Assert.That(ipcProto.RoundStart, Is.True);
            Assert.That(ipcProto.ExcludeFromRandomSpecies, Is.True);

            for (var i = 0; i < 100; i++)
            {
                Assert.That(HumanoidCharacterProfile.RandomSpecies().ID, Is.Not.EqualTo("Ipc"));
                Assert.That(HumanoidCharacterProfile.Random().Species, Is.Not.EqualTo("Ipc"));
            }

            var randomHumanoid = Server.System<RandomHumanoidSystem>();
            foreach (var settings in new[] { "DeathSquad", "DeathSquadFish", "ERTLeader", "EventHumanoid" })
            {
                for (var i = 0; i < 15; i++)
                {
                    var spawned = randomHumanoid.SpawnRandomHumanoid(settings, map.GridCoords, "Test");
                    Assert.That(SEntMan.HasComponent<FishIpcComponent>(spawned), Is.False, settings);
                }
            }
        });
    }

    private bool StartReboot(EntityUid user, EntityUid ipc)
    {
        // Перезапуск делает живой, мёртвое шасси само do-after не начинает.
        return Server.System<SharedDoAfterSystem>().TryStartDoAfter(new DoAfterArgs(
            SEntMan,
            user,
            0.05f,
            new FishDeadStartupDoAfterEvent(),
            eventTarget: ipc,
            target: ipc)
        {
            NeedHand = false,
            BreakOnMove = false,
            BreakOnDamage = false,
        });
    }

    private void StartHealingDoAfter(EntityUid user, EntityUid target, string itemProto)
    {
        var item = SSpawn(itemProto);
        Assert.That(Server.System<SharedDoAfterSystem>().TryStartDoAfter(new DoAfterArgs(
            SEntMan,
            user,
            0.05f,
            new HealingDoAfterEvent(),
            eventTarget: target,
            target: target,
            used: item)
        {
            NeedHand = false,
            BreakOnMove = false,
            BreakOnDamage = false,
        }), Is.True, itemProto);
    }

    private TimeSpan ActiveDelay(EntityUid user)
    {
        var doAfter = SComp<DoAfterComponent>(user);
        Assert.That(doAfter.DoAfters, Is.Not.Empty);
        return doAfter.DoAfters.Values.First(d => !d.Cancelled && !d.Completed).Args.Delay;
    }

}
