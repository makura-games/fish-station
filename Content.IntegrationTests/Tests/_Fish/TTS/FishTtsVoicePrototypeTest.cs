using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.TTS;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Fish.TTS;

/// <summary>
/// Голоса TTS, на которые ссылаются сущности и коллективный разум, должны существовать.
/// Сам внешний TTS API в интеграционном тесте не вызывается.
/// </summary>
[TestFixture]
public sealed class FishTtsVoicePrototypeTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task ReferencedVoices_ExistAndAreNamed()
    {
        var server = Pair.Server;

        await server.WaitAssertion(() =>
        {
            var protoMan = server.ProtoMan;
            var voices = protoMan.EnumeratePrototypes<TTSVoicePrototype>().ToList();
            Assert.That(voices, Is.Not.Empty, "Нет ни одного прототипа ttsVoice.");

            foreach (var voice in voices)
            {
                Assert.That(voice.Speaker, Is.Not.Empty, $"{voice.ID}: пустой Speaker.");
                Assert.That(voice.Provider, Is.Not.Empty, $"{voice.ID}: пустой Provider.");
            }

            foreach (var proto in protoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.TryGetComponent<TTSComponent>(out var tts, server.EntMan.ComponentFactory))
                    continue;

                if (tts.VoicePrototypeId is not { } voiceId || string.IsNullOrWhiteSpace(voiceId.Id))
                    continue;

                Assert.That(
                    protoMan.HasIndex(voiceId),
                    Is.True,
                    $"{proto.ID}: голос TTS {voiceId} не найден.");
            }

            foreach (var mind in protoMan.EnumeratePrototypes<CollectiveMindPrototype>())
            {
                if (mind.VoiceId is not { } voiceId || string.IsNullOrWhiteSpace(voiceId.Id))
                    continue;

                Assert.That(
                    protoMan.HasIndex(voiceId),
                    Is.True,
                    $"{mind.ID}: голос коллективного разума {voiceId} не найден.");
            }
        });
    }
}
