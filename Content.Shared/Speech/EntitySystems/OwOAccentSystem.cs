using System.Collections.Frozen;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech.Components;
// using Robust.Shared.Random;  // Fish-edit: отключение замены !
// using Robust.Shared.Timing;  // Fish-edit: отключение замены !

namespace Content.Shared.Speech.EntitySystems;

public sealed partial class OwOAccentSystem : RelayAccentSystem<OwOAccentComponent>
{
// Fish-start: отключение замены !
//    [Dependency] private IGameTiming _timing = default!;
//    [Dependency] private IRobustRandom _random = default!;

//    private static readonly IReadOnlyList<string> Faces =
//    [
//        " (•`ω´•)", " ;;w;;", " owo", " UwU", " >w<", " ^w^",
//    ];
// Fish-end: отключение замены !

    private static readonly FrozenDictionary<string, string> SpecialWords =
        new Dictionary<string, string>
        {
            { "you", "wu" },
        }.ToFrozenDictionary();

    public override string Accentuate(string message, Entity<OwOAccentComponent>? ent = null)
    {
// Fish-start: отключение замены !
//        var random = ent.HasValue
//            ? SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent.Value))
//            : _random;

//        foreach (var (word, repl) in SpecialWords)
//        {
//            message = message.Replace(word, repl);
//        }
// Fish-end: отключение замены !

        return AccentuateSunrise(message //.Replace("!", random.Pick(Faces))// Fish-edit: отключение замены !
            .Replace("r", "w")
            .Replace("R", "W")
            .Replace("l", "w")
            .Replace("L", "W")); // Sunrise-Edit - применяем русскую часть акцента
    }
}