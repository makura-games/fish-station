using Content.Shared.Mech.Components;
using Content.Shared.NPC.Components;
using Content.Shared.Vehicle.Components;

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

    /// <summary>
    /// Пока пилот управляет мехом, смена его фракций сразу переносится на мех.
    /// </summary>
    private void SyncMechFactionsFromPilot(EntityUid pilot)
    {
        // TrySetOperator не кладёт пилота в контейнер, поэтому смотрим VehicleOperatorComponent, как это уже делают стволы.
        if (!TryComp<VehicleOperatorComponent>(pilot, out var operatorComp) ||
            operatorComp.Vehicle is not { } vehicle ||
            !HasComp<MechComponent>(vehicle))
            return;

        // ClearFactions и AddFactions снова зовут RefreshFactions уже у меха, поэтому копируем только состав.
        if (SameFactions(pilot, vehicle))
            return;

        CopyFactionsFrom(pilot, vehicle);
    }

    private bool SameFactions(EntityUid pilot, EntityUid mech)
    {
        TryComp<NpcFactionMemberComponent>(pilot, out var pilotFaction);
        TryComp<NpcFactionMemberComponent>(mech, out var mechFaction);
        var pilotCount = pilotFaction?.Factions.Count ?? 0;
        var mechCount = mechFaction?.Factions.Count ?? 0;
        if (pilotCount != mechCount)
            return false;

        if (pilotCount == 0)
            return true;

        return pilotFaction!.Factions.SetEquals(mechFaction!.Factions);
    }
}
