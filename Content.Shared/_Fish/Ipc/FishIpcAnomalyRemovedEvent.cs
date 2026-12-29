namespace Content.Shared._Fish.Ipc;

/// <summary>
/// Аномалия снята с носителя. Поднимается после удаления выданных ею компонентов.
/// </summary>
[ByRefEvent]
public record struct FishIpcAnomalyRemovedEvent;
