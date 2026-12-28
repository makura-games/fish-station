using Content.Shared._Sunrise.TTS;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.Clothing;

/// <summary>
/// Заменяет TTS голос владельца пока надет данный предмет одежды не изменяя имя говорящего.
/// </summary>
[RegisterComponent]
public sealed partial class ClothingVoiceOverrideComponent : Component
{
    /// <summary>
    /// ID прототипа TTS голоса, который заменяет голос владельца, пока надет данный предмет.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<TTSVoicePrototype> VoiceId;
}
