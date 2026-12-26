using Robust.Shared.GameStates;

namespace Content.Shared._Fish.Storage;

/// <summary>
///     Приоритетные («избранные») предметы игрока. Звёздочка принадлежит персонажу, а не самому предмету:
///     при передаче другому игроку чужая отметка не переносится, при удалении предмета запись снимается.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(FishItemPrioritySystem))]
public sealed partial class FishItemPriorityComponent : Component
{
    /// <summary>
    ///     Предметы, которые этот персонаж пометил звёздочкой.
    /// </summary>
    [AutoNetworkedField]
    public HashSet<EntityUid> Items = new();

    /// <summary>
    ///     Список приоритетов нужен только владельцу: другие клиенты не должны видеть чужое избранное.
    /// </summary>
    public override bool SendOnlyToOwner => true;
}
