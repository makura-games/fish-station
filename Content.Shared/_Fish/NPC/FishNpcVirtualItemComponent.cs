namespace Content.Shared._Fish.NPC;

/// <summary>
/// Метка предмета из виртуального хранилища NPC. Игроки не могут его подобрать.
/// </summary>
[RegisterComponent]
public sealed partial class FishNpcVirtualItemComponent : Component
{
    [ViewVariables]
    public EntityUid Holder;

    [ViewVariables]
    public FishNpcVirtualItemKind Kind;

    /// <summary>
    /// Когда брошенный предмет нужно удалить, чтобы он не остался лутом.
    /// </summary>
    [ViewVariables]
    public TimeSpan DeleteAt;
}
