using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Необходимо сохранить исходное пространство имён частичного типа.
namespace Content.Server.Antag.Mimic;

public sealed partial class MobReplacementRuleComponent
{
    /*
     * Расширение Fish для правила MobReplacementRule: параметры спавна Прайм-мимика и диапазона целей.
     */

    /// <summary>
    /// Прототип, спавнящийся для первого (Прайм) мимика.
    /// </summary>
    [DataField]
    public EntProtoId PrimeProto = "FishMobMimicPrime";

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
