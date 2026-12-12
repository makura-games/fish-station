using Content.Shared.Actions;

namespace Content.Shared._Fish.Mimic;

/// <summary>
/// Pounce toward a target location, knocking down and damaging the first living mob hit.
/// </summary>
public sealed partial class MimicJumpActionEvent : WorldTargetActionEvent;

/// <summary>
/// Copy the appearance, name, and description of a nearby structure or storage entity.
/// </summary>
public sealed partial class MimicDisguiseActionEvent : EntityTargetActionEvent;

/// <summary>
/// Convert a nearby structure or storage entity into a lesser mimic.
/// </summary>
public sealed partial class MimicReproduceActionEvent : InstantActionEvent;
