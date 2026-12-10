using System.Linq;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Fish.Silicons;

[TestFixture]
public sealed class MmiGhostRoleTest
{
    [Test]
    public async Task EmptyMmiCannotBecomeGhostRole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid user = default;
        EntityUid mmi = default;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            mmi = entMan.SpawnEntity("MMI", map.GridCoords);
            entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, mmi);

            var ev = new UseInHandEvent(user);
            entMan.EventBus.RaiseLocalEvent(mmi, ev);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(mmi), Is.False);
            Assert.That(entMan.HasComponent<GhostRoleComponent>(mmi), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FilledMmiCanWipeMindAndBecomeGhostRole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid user = default;
        EntityUid mmi = default;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            mmi = entMan.SpawnEntity("MMIFilled", map.GridCoords);
            entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, mmi);

            var mindSystem = entMan.System<SharedMindSystem>();
            var mindId = mindSystem.CreateMind(null);
            mindSystem.TransferTo(mindId, mmi);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<MindContainerComponent>(mmi, out var mindContainer), Is.True);
            Assert.That(mindContainer!.HasMind, Is.True);
        });

        await server.WaitPost(() =>
        {
            var verbSystem = entMan.System<SharedVerbSystem>();
            var verbs = verbSystem.GetLocalVerbs(mmi, user, typeof(ActivationVerb));
            var wipeText = Loc.GetString("mmi-wipe-device-verb-text");
            var wipeVerb = verbs.FirstOrDefault(v => v.Text == wipeText);
            Assert.That(wipeVerb, Is.Not.Null);
            wipeVerb!.Act?.Invoke();
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<MindContainerComponent>(mmi, out var mindContainer), Is.True);
            Assert.That(mindContainer!.HasMind, Is.False);
        });

        await server.WaitPost(() =>
        {
            var ev = new UseInHandEvent(user);
            entMan.EventBus.RaiseLocalEvent(mmi, ev);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(mmi), Is.True);
            Assert.That(entMan.HasComponent<GhostRoleComponent>(mmi), Is.True);
        });

        // Removing the brain while searching should cancel the ghost role.
        await server.WaitPost(() =>
        {
            var mmiComp = entMan.GetComponent<MMIComponent>(mmi);
            entMan.System<ItemSlotsSystem>().TryEject(mmi, mmiComp.BrainSlotId, user, out _);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(mmi), Is.False);
            Assert.That(entMan.HasComponent<GhostRoleComponent>(mmi), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
