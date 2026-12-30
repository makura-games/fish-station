#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared._Fish.Silicons.Components;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Actions;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Fish.Silicons;

[TestFixture]
[TestOf(typeof(Content.Server._Fish.Silicons.SiliconBrainVoiceSystem))]
public sealed class SiliconBrainVoiceTest : GameTest
{
    [Test]
    public async Task BrainPaiAndMmiHaveVoiceSelectionAfterMapInit()
    {
        EntityUid brain = default;
        EntityUid boris = default;
        EntityUid sofia = default;
        EntityUid pai = default;
        EntityUid mmi = default;
        EntityUid humanBrain = default;

        await Server.WaitPost(() =>
        {
            brain = SSpawn("PositronicBrain");
            boris = SSpawn("Boris");
            sofia = SSpawn("Sofia");
            pai = SSpawn("PersonalAI");
            mmi = SSpawn("MMI");
            humanBrain = SSpawn("OrganHumanBrain");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                AssertHasVoiceSelection(brain);
                AssertHasVoiceSelection(boris);
                AssertHasVoiceSelection(sofia);
                AssertHasVoiceSelection(pai);
                AssertHasVoiceSelection(mmi);
                Assert.That(SEntMan.HasComponent<BorgVoiceComponent>(humanBrain), Is.False);
                Assert.That(SEntMan.HasComponent<FishSiliconVoiceComponent>(humanBrain), Is.False);
            });
        });
    }

    [Test]
    public async Task UninitializedSpawnDoesNotAddVoiceComponents()
    {
        var map = await Pair.CreateTestMap(false);
        EntityUid brain = default;
        EntityUid pai = default;
        var brainHadVoice = true;
        var paiHadVoice = true;

        await Server.WaitPost(() =>
        {
            brain = SSpawnAtPosition("PositronicBrain", map.GridCoords);
            pai = SSpawnAtPosition("PersonalAI", map.GridCoords);
            brainHadVoice = SEntMan.HasComponent<FishSiliconVoiceComponent>(brain)
                || SEntMan.HasComponent<BorgVoiceComponent>(brain);
            paiHadVoice = SEntMan.HasComponent<FishSiliconVoiceComponent>(pai)
                || SEntMan.HasComponent<BorgVoiceComponent>(pai);

            Server.System<SharedMapSystem>().InitializeMap(map.MapId);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(brainHadVoice, Is.False);
                Assert.That(paiHadVoice, Is.False);
                AssertHasVoiceSelection(brain);
                AssertHasVoiceSelection(pai);
            });
        });
    }

    private void AssertHasVoiceSelection(EntityUid uid)
    {
        Assert.That(SEntMan.HasComponent<FishSiliconVoiceComponent>(uid), Is.True);
        Assert.That(SEntMan.HasComponent<BorgVoiceComponent>(uid), Is.True);
        Assert.That(SEntMan.HasComponent<TTSComponent>(uid), Is.True);
        Assert.That(SComp<BorgVoiceComponent>(uid).SelectedVoiceId?.Id, Is.EqualTo("Portal2FactCore"));
        Assert.That(Server.System<ActionContainerSystem>().HasAction(uid, "ActionChangeBorgVoice"), Is.True);
    }
}
