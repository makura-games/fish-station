using Content.Shared.Actions;

namespace Content.Shared._Fish.Mimic;

/// <summary>
/// Совершить прыжок к указанной точке, сбивая с ног и нанося урон первому живому существу на пути.
/// </summary>
public sealed partial class MimicJumpActionEvent : WorldTargetActionEvent;

/// <summary>
/// Скопировать внешний вид, название и описание ближайшего хранилища или торгового автомата.
/// </summary>
public sealed partial class MimicDisguiseActionEvent : EntityTargetActionEvent;

/// <summary>
/// Превратить ближайшее подходящее хранилище или торговый автомат в обычного мимика.
/// </summary>
public sealed partial class MimicReproduceActionEvent : InstantActionEvent;
