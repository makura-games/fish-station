using Content.Shared._Sunrise.TTS;
using Robust.Shared.Prototypes;

// Необходимо поскольку этот partial класс расширяет ванильный тип и должен сохранять исходный namespace несмотря на расположение файла в _Fish.
#pragma warning disable IDE0130
namespace Content.Client.Silicons.Borgs;

public sealed partial class BorgVoiceWindow
{
    private readonly List<string> _voiceIds = new();
    private bool _updating;

    private void UpdateVoiceList(BorgVoiceChangeState state)
    {
        if (state.AvailableVoices == null || state.AvailableVoices.Count == 0)
            return;

        _updating = true;
        VoiceOptionButton.Clear();
        _voiceIds.Clear();

        // Показываем только разрешённые сервером голоса и текущий выбранный.
        var voices = new List<TTSVoicePrototype>();
        foreach (var voiceId in state.AvailableVoices)
        {
            if (_prototypeManager.TryIndex<TTSVoicePrototype>(voiceId, out var voice))
                voices.Add(voice);
        }

        if (state.CurrentVoiceId != null &&
            !ContainsVoice(voices, state.CurrentVoiceId) &&
            _prototypeManager.TryIndex<TTSVoicePrototype>(state.CurrentVoiceId, out var current))
        {
            voices.Add(current);
        }

        voices.Sort((a, b) => string.Compare(Loc.GetString(a.Name), Loc.GetString(b.Name), StringComparison.CurrentCulture));

        var selectedIndex = 0;
        for (var i = 0; i < voices.Count; i++)
        {
            var voice = voices[i];
            _voiceIds.Add(voice.ID);
            VoiceOptionButton.AddItem(Loc.GetString(voice.Name), i);

            if (voice.ID == state.CurrentVoiceId)
                selectedIndex = i;
        }

        if (_voiceIds.Count > 0)
            VoiceOptionButton.SelectId(selectedIndex);

        _updating = false;
    }

    private static bool ContainsVoice(List<TTSVoicePrototype> voices, string voiceId)
    {
        foreach (var voice in voices)
        {
            if (voice.ID == voiceId)
                return true;
        }

        return false;
    }
}
