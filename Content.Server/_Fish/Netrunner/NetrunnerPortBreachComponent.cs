using Content.Shared.Access;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.Netrunner;

/// <summary>Tracks a temporary PortBreach access wipe so original access can be restored if untouched.</summary>
[RegisterComponent]
public sealed partial class NetrunnerPortBreachComponent : Component
{
    /// <summary>Entity owning the AccessReaderComponent whose access lists were temporarily cleared.</summary>
    public EntityUid ReaderEntity;

    /// <summary>Deep copy of the original AccessLists to restore when the breach expires.</summary>
    public List<HashSet<ProtoId<AccessLevelPrototype>>> SavedAccessLists = new();
}
