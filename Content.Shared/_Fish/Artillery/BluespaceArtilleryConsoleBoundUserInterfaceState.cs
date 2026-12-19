using Content.Shared._Sunrise.BluespaceArtillery;
using Content.Shared.Shuttles.BUIStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Fish.Artillery;

[Serializable, NetSerializable]
public sealed partial class BluespaceArtilleryConsoleBoundUserInterfaceState : BoundUserInterfaceState
{
    public ArtilleryVector2 TargetCoordinates;
    public List<BluespaceArtilleryFireMode> FireModes;
    public int SelectedFireMode;
    public bool PreviewEnabled;
    public bool IsLinked;
    public bool IsArtilleryPowered;
    public bool IsCharging;
    public bool IsOnCooldown;
    public float CooldownRemaining;
    public Dictionary<NetEntity, string> AvailableStations;
    public NetEntity? SelectedStation;
    public Dictionary<NetEntity, string> AvailableTargets;
    public NetEntity? SelectedTarget;
    public NavInterfaceState? NavState;

    public BluespaceArtilleryConsoleBoundUserInterfaceState(
        ArtilleryVector2 targetCoordinates,
        List<BluespaceArtilleryFireMode> fireModes,
        int selectedFireMode,
        bool previewEnabled,
        bool isLinked,
        bool isArtilleryPowered,
        bool isCharging,
        bool isOnCooldown,
        float cooldownRemaining,
        Dictionary<NetEntity, string> availableStations,
        NetEntity? selectedStation,
        Dictionary<NetEntity, string> availableTargets,
        NetEntity? selectedTarget,
        NavInterfaceState? navState)
    {
        TargetCoordinates = targetCoordinates;
        FireModes = fireModes;
        SelectedFireMode = selectedFireMode;
        PreviewEnabled = previewEnabled;
        IsLinked = isLinked;
        IsArtilleryPowered = isArtilleryPowered;
        IsCharging = isCharging;
        IsOnCooldown = isOnCooldown;
        CooldownRemaining = cooldownRemaining;
        AvailableStations = availableStations;
        SelectedStation = selectedStation;
        AvailableTargets = availableTargets;
        SelectedTarget = selectedTarget;
        NavState = navState;
    }
}
