using Content.Shared._Sunrise.TTS;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.Clothing;

/// <summary>
/// Overrides the wearer's TTS voice while this clothing item is equipped without changing the speaker's name.
/// </summary>
[RegisterComponent]
public sealed partial class ClothingVoiceOverrideComponent : Component
{
    [DataField(required: true)]
    public ProtoId<TTSVoicePrototype> VoiceId;
}
