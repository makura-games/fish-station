using Content.Shared._Fish.Humanoid;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Humanoid.Prototypes;

public sealed partial class RandomHumanoidSettingsPrototype
{
    /// <summary>
    /// Ограничения рандомизации внешности и TTS. Если не заданы, используется обычная полная рандомизация.
    /// </summary>
    [DataField]
    public FishRandomHumanoidRestrictions? FishRestrictions { get; private set; }
}
