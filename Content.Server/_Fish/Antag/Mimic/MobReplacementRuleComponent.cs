using Robust.Shared.Prototypes;

// Подавляем предупреждение, так как файл физически находится в другой папке
// ReSharper disable once CheckNamespace
namespace Content.Server.Antag.Mimic;

public sealed partial class MobReplacementRuleComponent
{
    /// <summary>
    /// Прототип, спавнящийся для первого (Прайм) мимика.
    /// </summary>
    [DataField]
    public EntProtoId PrimeProto = "FishMobMimicPrimeFish";

    /// <summary>
    /// Минимальное количество сущностей для замены при активации правила.
    /// </summary>
    [DataField]
    public int MinSpawns = 3;

    /// <summary>
    /// Максимальное количество сущностей для замены при активации правила.
    /// </summary>
    [DataField]
    public int MaxSpawns = 6;

    /// <summary>
    /// Должен ли первый заспавненный мимик иметь прототип <see cref="PrimeProto"/>.
    /// </summary>
    [DataField]
    public bool SpawnPrime = true;
}
