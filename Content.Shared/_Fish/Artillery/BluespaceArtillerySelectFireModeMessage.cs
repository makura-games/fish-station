using Robust.Shared.Serialization;

namespace Content.Shared._Fish.Artillery;

/// <summary>
/// Сообщение BUI для выбора пресета залпа на консоли БСА.
/// </summary>
[Serializable, NetSerializable]
public sealed class BluespaceArtillerySelectFireModeMessage(int fireModeIndex) : BoundUserInterfaceMessage
{
    /// <summary>
    /// Индекс выбранного режима залпа.
    /// </summary>
    public int FireModeIndex { get; } = fireModeIndex;
}
