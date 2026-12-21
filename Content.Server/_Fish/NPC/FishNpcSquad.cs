using Robust.Shared.Map;

namespace Content.Server._Fish.NPC;

/// <summary>
/// Серверное состояние отряда. Не сущность: старый HTN и карты не затрагиваются.
/// </summary>
public sealed class FishNpcSquad
{
    public int Id;
    public string Faction = string.Empty;
    public MapId MapId;
    public int PreferredSize = 4;
    public int InitialSize = 4;
    public EntityUid? FocusTarget;
    public bool Retreating;
    public readonly List<EntityUid> Members = new();
    public EntityUid? Leader;
    public EntityUid? Messenger;
    public EntityCoordinates? ThreatCoordinates;
    public EntityUid? ThreatEntity;
    public TimeSpan ThreatMemoryUntil;
    public bool Alerted;
    public bool Casualties;
    public bool CoveringWounded;
    public bool BoundPhase;
    public readonly HashSet<int> ContactedSquads = new();
    public readonly List<EntityCoordinates> HoldPoints = new();
}
