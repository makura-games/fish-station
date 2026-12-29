using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Fish.Zeus;

/// <summary>
/// Маркер импланта Зевса: предмет вживляется в владельца по UseInHand.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ZeusLightningImplantComponent : Component
{
}

/// <summary>
/// Полный иммунитет к электричеству, пока установлен хотя бы один имплант Зевса.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ZeusElectricityImmunityComponent : Component
{
}

/// <summary>
/// Маркер молнии импланта Зевса: удар обходит изоляцию и защиту одежды.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ZeusLightningBoltComponent : Component
{
}

/// <summary>
/// Невидимая точка, в которую бьёт молния при выборе клетки мира.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ZeusLightningAnchorComponent : Component
{
    /// <summary>
    /// Прототип молнии, которой ударят по якорю.
    /// </summary>
    [DataField]
    public EntProtoId LightningPrototype = "FishLightningZeus";
}
