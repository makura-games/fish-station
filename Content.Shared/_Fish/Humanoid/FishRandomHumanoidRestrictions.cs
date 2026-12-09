using Content.Shared._Sunrise.TTS;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.Humanoid;

/// <summary>
/// Ограничения рандомизации профиля для <see cref="Content.Shared.Humanoid.Prototypes.RandomHumanoidSettingsPrototype"/>.
/// Случайными остаются только цвета кожи/глаз и маркинги из <see cref="MarkingLayers"/>;
/// телосложение сбрасывается к стандартному, а TTS выбирается из списков по полу.
/// </summary>
[DataDefinition]
public sealed partial class FishRandomHumanoidRestrictions
{
    /// <summary>
    /// Слои маркингов, которые сохраняются после рандомизации. Остальные маркинги удаляются.
    /// </summary>
    [DataField]
    public HashSet<HumanoidVisualLayers> MarkingLayers = new() { HumanoidVisualLayers.Hair };

    /// <summary>
    /// TTS-голоса для мужского пола. Пустой список оставляет случайный голос.
    /// </summary>
    [DataField]
    public List<ProtoId<TTSVoicePrototype>> MaleVoices = new();

    /// <summary>
    /// TTS-голоса для женского пола. Пустой список оставляет случайный голос.
    /// </summary>
    [DataField]
    public List<ProtoId<TTSVoicePrototype>> FemaleVoices = new();
}
