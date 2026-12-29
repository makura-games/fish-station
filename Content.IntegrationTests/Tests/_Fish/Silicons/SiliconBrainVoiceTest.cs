#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.TTS;
using Content.Server.Silicons.Borgs;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Actions;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.Silicons;

[TestFixture]
[TestOf(typeof(SiliconVoiceSystem))]
public sealed class SiliconBrainVoiceTest : GameTest
{
    private const string PickedVoice = "Charlotte";
    private const string OtherVoice = "SpaceMarines2Dow";

    [Test]
    public async Task BrainPaiAndMmiHaveVoiceSelectionWithoutBorg()
    {
        EntityUid brain = default;
        EntityUid boris = default;
        EntityUid sofia = default;
        EntityUid pai = default;
        EntityUid mmi = default;
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            brain = SSpawn("PositronicBrain");
            boris = SSpawn("Boris");
            sofia = SSpawn("Sofia");
            pai = SSpawn("PersonalAI");
            mmi = SSpawn("MMI");
            human = SSpawn("MobHuman");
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
                Assert.That(SEntMan.HasComponent<BorgVoiceComponent>(human), Is.False);
            });
        });
    }

    [Test]
    public async Task ControlledBrainAndPaiCanChangeVoice()
    {
        var session = Pair.Player!;
        var previous = session.AttachedEntity;
        EntityUid brain = default;
        EntityUid pai = default;
        var brainChanged = false;
        var paiChanged = false;
        string? brainVoice = null;
        string? paiVoice = null;
        ProtoId<TTSVoicePrototype>? brainSpeech = null;

        await Server.WaitPost(() =>
        {
            brain = SSpawn("PositronicBrain");
            pai = SSpawn("PersonalAI");
            var voices = Server.System<SiliconVoiceSystem>();

            Server.PlayerMan.SetAttachedEntity(session, brain);
            brainChanged = voices.TryChangeVoice(brain, PickedVoice, session);
            brainVoice = SComp<BorgVoiceComponent>(brain).SelectedVoiceId;
            var speech = new TransformSpeakerVoiceEvent(brain, "Portal2FactCore");
            SEntMan.EventBus.RaiseLocalEvent(brain, speech);
            brainSpeech = speech.VoiceId;

            Server.PlayerMan.SetAttachedEntity(session, pai);
            paiChanged = voices.TryChangeVoice(pai, OtherVoice, session);
            paiVoice = SComp<BorgVoiceComponent>(pai).SelectedVoiceId;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(brainChanged, Is.True);
                Assert.That(brainVoice, Is.EqualTo(PickedVoice));
                Assert.That(brainSpeech?.Id, Is.EqualTo(PickedVoice));
                Assert.That(paiChanged, Is.True);
                Assert.That(paiVoice, Is.EqualTo(OtherVoice));
            });
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
    }

    [Test]
    public async Task VoiceChangeRejectsForeignActorAndUnavailableVoice()
    {
        var session = Pair.Player!;
        var previous = session.AttachedEntity;
        EntityUid brain = default;
        EntityUid other = default;
        var foreignChanged = true;
        var missingChanged = true;
        var hiddenChanged = true;
        string? voiceAfter = null;

        await Server.WaitPost(() =>
        {
            brain = SSpawn("PositronicBrain");
            other = SSpawn("PersonalAI");
            var voices = Server.System<SiliconVoiceSystem>();

            Server.PlayerMan.SetAttachedEntity(session, other);
            foreignChanged = voices.TryChangeVoice(brain, PickedVoice, session);

            Server.PlayerMan.SetAttachedEntity(session, brain);
            missingChanged = voices.TryChangeVoice(brain, "NotARealTtsVoice", session);
            hiddenChanged = voices.TryChangeVoice(brain, "Biden", session);
            voiceAfter = SComp<BorgVoiceComponent>(brain).SelectedVoiceId;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(foreignChanged, Is.False);
                Assert.That(missingChanged, Is.False);
                Assert.That(hiddenChanged, Is.False);
                Assert.That(voiceAfter, Is.EqualTo("Portal2FactCore"));
            });
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
    }

    [Test]
    public async Task SelectedVoiceSurvivesMmiAndBorgTransfers()
    {
        var session = Pair.Player!;
        var previous = session.AttachedEntity;
        EntityUid brain = default;
        EntityUid mmi = default;
        EntityUid borg = default;
        var changed = false;
        var insertedMmi = false;
        var insertedBorg = false;
        string? mmiVoice = null;
        string? borgVoice = null;
        string? extractedMmiVoice = null;
        string? extractedBrainVoice = null;

        await Server.WaitPost(() =>
        {
            brain = SSpawn("PositronicBrain");
            mmi = SSpawn("MMI");
            borg = SSpawn("BorgChassisGeneric");
            Server.PlayerMan.SetAttachedEntity(session, brain);
            changed = Server.System<SiliconVoiceSystem>().TryChangeVoice(brain, PickedVoice, session);

            insertedMmi = Server.System<ItemSlotsSystem>().TryInsert(mmi, "brain_slot", brain, null);
            mmiVoice = SComp<BorgVoiceComponent>(mmi).SelectedVoiceId;

            var chassis = SComp<BorgChassisComponent>(borg);
            insertedBorg = Server.System<SharedContainerSystem>().Insert(mmi, chassis.BrainContainer);
            borgVoice = SComp<BorgVoiceComponent>(borg).SelectedVoiceId;

            Server.System<SharedContainerSystem>().Remove(mmi, chassis.BrainContainer);
            extractedMmiVoice = SComp<BorgVoiceComponent>(mmi).SelectedVoiceId;

            Server.System<ItemSlotsSystem>().TryEject(mmi, "brain_slot", null, out _);
            extractedBrainVoice = SComp<BorgVoiceComponent>(brain).SelectedVoiceId;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(changed, Is.True);
                Assert.That(insertedMmi, Is.True);
                Assert.That(mmiVoice, Is.EqualTo(PickedVoice));
                Assert.That(insertedBorg, Is.True);
                Assert.That(borgVoice, Is.EqualTo(PickedVoice));
                Assert.That(extractedMmiVoice, Is.EqualTo(PickedVoice));
                Assert.That(extractedBrainVoice, Is.EqualTo(PickedVoice));
            });
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
    }

    [Test]
    public async Task HumanBrainVoiceSurvivesMmiTransfer()
    {
        var session = Pair.Player!;
        var previous = session.AttachedEntity;
        EntityUid brain = default;
        EntityUid mmi = default;
        var inserted = false;
        var changed = false;
        var ejected = false;
        var reinserted = false;
        var brainHasBorgVoice = false;
        var brainHasTts = false;
        string? brainVoiceAfterChange = null;
        string? mmiVoiceAfterChange = null;
        string? extractedBrainVoice = null;
        string? resetMmiVoice = null;
        string? restoredMmiVoice = null;

        await Server.WaitPost(() =>
        {
            brain = SSpawn("OrganHumanBrain");
            mmi = SSpawn("MMI");

            brainHasBorgVoice = SEntMan.HasComponent<BorgVoiceComponent>(brain);
            brainHasTts = SEntMan.HasComponent<TTSComponent>(brain);

            inserted = Server.System<ItemSlotsSystem>().TryInsert(mmi, "brain_slot", brain, null);
            Server.PlayerMan.SetAttachedEntity(session, mmi);
            changed = Server.System<SiliconVoiceSystem>().TryChangeVoice(mmi, PickedVoice, session);
            brainVoiceAfterChange = SComp<TTSComponent>(brain).VoicePrototypeId;
            mmiVoiceAfterChange = SComp<BorgVoiceComponent>(mmi).SelectedVoiceId;

            ejected = Server.System<ItemSlotsSystem>().TryEject(mmi, "brain_slot", null, out _);
            extractedBrainVoice = SComp<TTSComponent>(brain).VoicePrototypeId;
            resetMmiVoice = SComp<BorgVoiceComponent>(mmi).SelectedVoiceId;

            reinserted = Server.System<ItemSlotsSystem>().TryInsert(mmi, "brain_slot", brain, null);
            restoredMmiVoice = SComp<BorgVoiceComponent>(mmi).SelectedVoiceId;
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(brainHasBorgVoice, Is.False);
                Assert.That(brainHasTts, Is.True);
                Assert.That(inserted, Is.True);
                Assert.That(changed, Is.True);
                Assert.That(brainVoiceAfterChange, Is.EqualTo("Portal2FactCore"));
                Assert.That(mmiVoiceAfterChange, Is.EqualTo(PickedVoice));
                Assert.That(ejected, Is.True);
                Assert.That(extractedBrainVoice, Is.EqualTo(PickedVoice));
                Assert.That(resetMmiVoice, Is.EqualTo("Portal2FactCore"));
                Assert.That(reinserted, Is.True);
                Assert.That(restoredMmiVoice, Is.EqualTo(PickedVoice));
            });
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
    }

    private void AssertHasVoiceSelection(EntityUid uid)
    {
        Assert.That(SEntMan.HasComponent<BorgVoiceComponent>(uid), Is.True);
        Assert.That(SEntMan.HasComponent<TTSComponent>(uid), Is.True);
        Assert.That(SComp<BorgVoiceComponent>(uid).SelectedVoiceId?.Id, Is.EqualTo("Portal2FactCore"));

        var granted = false;
        if (SEntMan.TryGetComponent<ActionGrantComponent>(uid, out var grant))
        {
            foreach (var action in grant.ActionEntities)
            {
                if (SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "ActionChangeBorgVoice")
                    granted = true;
            }
        }

        Assert.That(granted, Is.True);
    }
}
