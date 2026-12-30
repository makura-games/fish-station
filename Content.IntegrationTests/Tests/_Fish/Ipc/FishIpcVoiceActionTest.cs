#nullable enable
using Content.Shared._Fish.Ipc;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Anomaly.Components;
using Content.Shared.Emp;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Server.Anomaly;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Ipc;

/// <summary>
/// Кнопка смены голоса КПБ не должна пропадать после аномалии, ЭМИ, разряда, крита, смерти и реанимации.
/// </summary>
[TestFixture]
public sealed class FishIpcVoiceActionTest : FishIpcGameTest
{
    private static readonly EntProtoId VoiceAction = "ActionChangeBorgVoice";
    private static readonly EntProtoId PulseAction = "ActionAnomalyPulse";
    private static readonly EntProtoId AnomalyTrap = "AnomalyTrapPyroclastic";

    [Test]
    public async Task FreshIpc_HasVoiceAction()
    {
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountActions(ipc, VoiceAction), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task AnomalyHost_KeepsVoiceAction_AndLosesPulseAfterCure()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;
        ComponentRegistry? injection = null;

        await Server.WaitPost(() =>
        {
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
        });

        await Server.WaitAssertion(() =>
        {
            injection = ReadAnomalyInjection();
        });

        await Server.WaitPost(() =>
        {
            SEntMan.AddComponents(ipc, injection!);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<InnerBodyAnomalyComponent>(ipc), Is.True);
                Assert.That(CountActions(ipc, VoiceAction), Is.EqualTo(1));
                Assert.That(CountActions(ipc, PulseAction), Is.EqualTo(1));
                Assert.That(SEntMan.HasComponent<ActionGrantComponent>(ipc), Is.True);
            });
        });

        await Server.WaitPost(() =>
        {
            Server.System<AnomalySystem>().ChangeAnomalyHealth(ipc, -100f);
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<InnerBodyAnomalyComponent>(ipc), Is.False);
                Assert.That(CountActions(ipc, VoiceAction), Is.EqualTo(1));
                Assert.That(CountActions(ipc, PulseAction), Is.EqualTo(0));
                Assert.That(CountContainedActions(ipc, PulseAction), Is.EqualTo(0));
                Assert.That(SEntMan.HasComponent<ActionGrantComponent>(ipc), Is.True);
            });
        });
    }

    [Test]
    public async Task EmpDrainCritDeathRevive_DoNotRemoveVoiceAction()
    {
        var map = await Pair.CreateTestMap();
        EntityUid ipc = default;

        await Server.WaitPost(() =>
        {
            DisableDamageVariance();
            ipc = SSpawnAtPosition("MobIpc", map.GridCoords);
            Server.System<SharedEmpSystem>().EmpPulse(map.MapCoords, 2f, 10_000f, TimeSpan.FromSeconds(2));
            SetCellCharge(ipc, 0f);
        });

        await RunSeconds(1.2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FishIpcComponent>(ipc).PowerDown, Is.True);
            Assert.That(CountActions(ipc, VoiceAction), Is.EqualTo(1));
        });

        await Server.WaitPost(() =>
        {
            SetCellCharge(ipc, 600f);
            Hurt(ipc, "Blunt", 120f);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Critical));
            Assert.That(CountActions(ipc, VoiceAction), Is.EqualTo(1));
        });

        await Server.WaitPost(() =>
        {
            Server.System<MobStateSystem>().ChangeMobState(ipc, MobState.Dead);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(CountActions(ipc, VoiceAction), Is.EqualTo(1));
        });

        await Server.WaitPost(() =>
        {
            Server.System<DamageableSystem>().ClearAllDamage(ipc);
            Server.System<MobStateSystem>().ChangeMobState(ipc, MobState.Alive);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MobStateComponent>(ipc).CurrentState, Is.EqualTo(MobState.Alive));
            Assert.That(CountActions(ipc, VoiceAction), Is.EqualTo(1));
        });
    }

    private ComponentRegistry ReadAnomalyInjection()
    {
        var trap = SProtoMan.Index(AnomalyTrap);
        Assert.That(trap.Components.TryGetValue(SEntMan.ComponentFactory.GetComponentName<InnerBodyAnomalyInjectorComponent>(), out var injectorEntry), Is.True);
        var injector = (InnerBodyAnomalyInjectorComponent) injectorEntry!.Component;
        return injector.InjectionComponents;
    }

    private int CountContainedActions(EntityUid uid, EntProtoId prototype)
    {
        if (!SEntMan.TryGetComponent(uid, out ActionsContainerComponent? container))
            return 0;

        var count = 0;
        foreach (var action in container.Container.ContainedEntities)
        {
            if (SEntMan.TryGetComponent(action, out MetaDataComponent? meta) &&
                meta.EntityPrototype?.ID == prototype.Id)
            {
                count++;
            }
        }

        return count;
    }

    private int CountActions(EntityUid uid, EntProtoId prototype)
    {
        if (!SEntMan.TryGetComponent(uid, out ActionsComponent? actions))
            return 0;

        var count = 0;
        foreach (var action in actions.Actions)
        {
            if (SEntMan.TryGetComponent(action, out MetaDataComponent? meta) &&
                meta.EntityPrototype?.ID == prototype.Id)
            {
                count++;
            }
        }

        return count;
    }
}
