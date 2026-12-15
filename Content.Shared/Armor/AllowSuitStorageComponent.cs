using Content.Shared.Whitelist;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared.Armor;

/// <summary>
///     Used on outerclothing to allow use of suit storage
/// </summary>
[RegisterComponent]
public sealed partial class AllowSuitStorageComponent : Component
{
    /// <summary>
    /// Whitelist for what entities are allowed in the suit storage slot.
    /// </summary>
    // Fish-start - whitelist должен объединяться между родителями прототипов по вложенным полям:
    // так tags одного родителя и components другого дополняют друг друга в suit storage.
    // Одинаковые вложенные ключи при этом не объединяются, а разрешаются по приоритету наследования:
    // значение первого родителя побеждает, значение остальных отбрасывается.
    [DataField]
    [AlwaysPushInheritance]
    public EntityWhitelist Whitelist = new()
    {
        Components = new[] {"Item"}
    };
    // Fish-end
}
