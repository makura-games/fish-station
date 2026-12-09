using Robust.Shared.Serialization;

namespace Content.Shared._Fish.Artillery;

[Serializable, NetSerializable]
public sealed class BluespaceArtillerySelectFireModeMessage(int fireModeIndex) : BoundUserInterfaceMessage
{
    public int FireModeIndex { get; } = fireModeIndex;
}
