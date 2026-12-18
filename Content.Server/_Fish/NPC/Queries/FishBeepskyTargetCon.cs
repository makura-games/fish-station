using Content.Server.NPC.Queries.Considerations;

namespace Content.Server._Fish.NPC.Queries;

/// <summary>
/// Fish: пропускает только цели Бипски — враждебных станции мобов, людей в розыске СБ,
/// а после EMAG также людей с имплантом защиты разума (МШ). См. NPCUtilitySystem.FishBeepsky.
/// </summary>
public sealed partial class FishBeepskyTargetCon : UtilityConsideration
{
}
