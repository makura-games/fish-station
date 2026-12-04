using System.Linq;
using Content.Shared._Fish.Humanoid;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

// ReSharper disable once CheckNamespace
namespace Content.Server.Humanoid.Systems;

public sealed partial class RandomHumanoidSystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>
    /// Применяет <see cref="FishRandomHumanoidRestrictions"/> к уже случайному профилю:
    /// оставляет только разрешённые слои маркингов, сбрасывает телосложение и ограничивает TTS.
    /// </summary>
    private HumanoidCharacterProfile ApplyFishRestrictions(
        RandomHumanoidSettingsPrototype settings,
        HumanoidCharacterProfile profile)
    {
        if (settings.FishRestrictions is not { } restrictions ||
            !ProtoMan.TryIndex(profile.Species, out var species))
        {
            return profile;
        }

        var markings = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (organ, layers) in profile.Appearance.Markings)
        {
            var allowedLayers = new Dictionary<HumanoidVisualLayers, List<Marking>>();
            foreach (var (layer, layerMarkings) in layers)
            {
                if (restrictions.MarkingLayers.Contains(layer))
                    allowedLayers[layer] = layerMarkings.Select(marking => marking.DeepClone()).ToList();
            }

            markings[organ] = allowedLayers;
        }

        // EnsureValid возвращает обязательные маркинги расы, если они были удалены вместе с остальными.
        var appearance = HumanoidCharacterAppearance.EnsureValid(
            profile.Appearance.WithMarkings(markings),
            profile.Species,
            profile.Sex);

        profile = profile
            .WithCharacterAppearance(appearance)
            .WithBodyType(SunriseHumanoidProfileDefaults.GetDefaultBodyType(species, profile.Sex, ProtoMan));

        var voices = GetFishVoices(restrictions, profile.Sex);
        if (voices.Count > 0)
            profile = profile.WithTtsVoice(_random.Pick(voices));

        return profile;
    }

    private static List<ProtoId<TTSVoicePrototype>> GetFishVoices(FishRandomHumanoidRestrictions restrictions, Sex sex)
    {
        return sex switch
        {
            Sex.Male => restrictions.MaleVoices,
            Sex.Female => restrictions.FemaleVoices,
            _ => restrictions.MaleVoices.Concat(restrictions.FemaleVoices).ToList(),
        };
    }
}
