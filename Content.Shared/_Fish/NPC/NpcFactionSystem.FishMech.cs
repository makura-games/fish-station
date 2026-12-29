using Content.Shared.NPC.Components;

namespace Content.Shared.NPC.Systems;

public sealed partial class NpcFactionSystem
{
    /// <summary>
    /// Копирует фракции пилота на мех. Пустой мех остаётся без фракции.
    /// </summary>
    public void CopyFactionsFrom(EntityUid source, EntityUid target)
    {
        ClearFactions(target);
        if (!TryComp<NpcFactionMemberComponent>(source, out var sourceFaction) || sourceFaction.Factions.Count == 0)
            return;

        AddFactions(target, sourceFaction.Factions);
    }
}
