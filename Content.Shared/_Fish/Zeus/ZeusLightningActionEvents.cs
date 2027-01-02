using Content.Shared.Actions;

namespace Content.Shared._Fish.Zeus;

/// <summary>
/// Разряд молний вокруг владельца импланта.
/// </summary>
public sealed partial class ZeusLightningBurstActionEvent : InstantActionEvent;

/// <summary>
/// Удар молнией в выбранную точку мира.
/// </summary>
public sealed partial class ZeusLightningStrikeActionEvent : WorldTargetActionEvent;

/// <summary>
/// Выстрел молнией по сущности или точке мира.
/// </summary>
public sealed partial class ZeusLightningBoltActionEvent : WorldTargetActionEvent;
