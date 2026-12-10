namespace Content.Server._Fish.Silicons.Borgs.Components;

/// <summary>
/// Fish: маркер того, что гостовая роль на мозге создана системой ММИ.
/// Позволяет при извлечении не трогать роли, созданные заранее через ForceMakeGhostRoleVerbSystem.
/// </summary>
[RegisterComponent]
public sealed partial class MmiGhostRoleComponent : Component;
