using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared.EntityTable.Conditions;

/// <summary>
/// Condition that passes only if the server player count is within a certain range.
/// </summary>
public sealed partial class PlayerCountCondition : EntityTableCondition
{
    /// <summary>
    /// Minimum players of needed for this condition to succeed. Inclusive.
    /// </summary>
    [DataField]
    public int Min = int.MinValue;

    /// <summary>
    /// Maximum numbers of players there can be for this condition to succeed. Inclusive.
    /// </summary>
    [DataField]
    public int Max = int.MaxValue;

    // Fish-edit - нельзя кэшировать ISharedPlayerManager в static между серверами в тестах
    // private static ISharedPlayerManager? _playerManager;

    protected override bool EvaluateImplementation(EntityTableSelector root, IEntityManager entMan, IPrototypeManager proto, EntityTableContext ctx)
    {
        // Fish-start - всегда получаем ISharedPlayerManager текущего инстанса через IoCManager
        // Don't resolve this repeatedly
        // _playerManager ??= IoCManager.Resolve<ISharedPlayerManager>();

        var playerCount = IoCManager.Resolve<ISharedPlayerManager>().PlayerCount;
        // Fish-end

        return playerCount >= Min && playerCount <= Max;
    }
}
