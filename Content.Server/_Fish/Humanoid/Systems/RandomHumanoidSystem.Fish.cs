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
    [Dependency] private MarkingManager _marking = default!;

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

        var markingData = _marking.GetMarkingData(profile.Species);
        var markings = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (organ, organData) in markingData)
        {
            var randomLayers = profile.Appearance.Markings.GetValueOrDefault(organ);
            var layers = new Dictionary<HumanoidVisualLayers, List<Marking>>();
            foreach (var layer in organData.Layers)
            {
                layers[layer] = restrictions.MarkingLayers.Contains(layer) &&
                                randomLayers?.TryGetValue(layer, out var layerMarkings) == true
                    ? layerMarkings.Select(marking => marking.DeepClone()).ToList()
                    : new List<Marking>();
            }

            markings[organ] = layers;
        }

        // EnsureValid возвращает обязательные маркинги расы, если они были удалены вместе с остальными.
        var appearance = HumanoidCharacterAppearance.EnsureValid(
            profile.Appearance.WithMarkings(markings),
            profile.Species,
            profile.Sex);

        foreach (var (organ, organData) in markingData)
        {
            if (!appearance.Markings.TryGetValue(organ, out var layers))
            {
                layers = new Dictionary<HumanoidVisualLayers, List<Marking>>();
                appearance.Markings[organ] = layers;
            }

            foreach (var layer in organData.Layers)
            {
                layers.TryAdd(layer, new List<Marking>());
            }
        }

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
