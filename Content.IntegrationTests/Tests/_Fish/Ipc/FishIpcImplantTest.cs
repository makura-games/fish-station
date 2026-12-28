#nullable enable
using Content.Server._Sunrise.Interrogator;
using Content.Server.Implants;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.Interrogator;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Fish.Ipc;

/// <summary>
/// Проверяет запрет вкалывания имплантов в КПБ и извлечение любых стартовых имплантов через ImplantExtractor.
/// </summary>
[TestFixture]
public sealed class FishIpcImplantTest : FishIpcGameTest
{
    [Test]
    public async Task Implanter_CannotInjectIpc_StartingImplantsRemain()
    {
        EntityUid ipc = default;
        EntityUid implanter = default;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
            implanter = SSpawn("MindShieldImplanter");

            var implanterComp = SComp<ImplanterComponent>(implanter);
            var implanters = Server.System<ImplanterSystem>();

            // Через обычный имплантер вколоть нельзя даже при обходе blacklist.
            var afterInteract = new AfterInteractEvent(ipc, implanter, ipc, SEntMan.GetComponent<TransformComponent>(ipc).Coordinates, canReach: true);
            SEntMan.EventBus.RaiseLocalEvent(implanter, afterInteract);
            Assert.That(implanters.CanImplant(ipc, ipc, (implanter, implanterComp), out _, out _), Is.False);

            implanterComp.Blacklist = null;
            Assert.That(implanters.CanImplant(ipc, ipc, (implanter, implanterComp), out _, out _), Is.False);
            Assert.That(implanterComp.ImplanterSlot.HasItem, Is.True);

            // Стартовые импланты через AddImplants (ForceImplant) на КПБ работают.
            Server.System<SubdermalImplantSystem>().AddImplants(ipc, ["MindShieldImplant", "BluespaceImplant"]);
        });

        await Server.WaitAssertion(() =>
        {
            var implanted = SComp<ImplantedComponent>(ipc);
            Assert.That(implanted.ImplantContainer.ContainedEntities, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task ImplantExtractor_ExtractsAllStartingImplantsFromIpc()
    {
        EntityUid ipc = default;
        EntityUid extractor = default;

        await Server.WaitPost(() =>
        {
            ipc = SSpawn("MobIpc");
            extractor = SSpawn("ImplantExtractor");

            Server.System<SubdermalImplantSystem>().AddImplants(ipc, ["MindShieldImplant", "BluespaceImplant"]);

            SComp<ApcPowerReceiverComponent>(extractor).NeedsPower = false;
            var interrogatorComp = SComp<InterrogatorComponent>(extractor);
            interrogatorComp.ExtractionTime = 0.5f;

            var interrogators = Server.System<InterrogatorSystem>();
            Assert.That(interrogators.InsertBody(extractor, ipc, interrogatorComp), Is.True);
            SEntMan.EnsureComponent<ActiveInterrogatorComponent>(extractor);
        });

        await RunSeconds(1.2f);

        await Server.WaitAssertion(() =>
        {
            var implanted = SComp<ImplantedComponent>(ipc);
            var interrogatorComp = SComp<InterrogatorComponent>(extractor);

            Assert.Multiple(() =>
            {
                Assert.That(implanted.ImplantContainer.ContainedEntities, Is.Empty);
                Assert.That(interrogatorComp.BodyContainer.ContainedEntity, Is.Null);
            });
        });
    }
}
