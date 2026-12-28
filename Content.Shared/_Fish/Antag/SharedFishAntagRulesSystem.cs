using System.Collections.Generic;
using Content.Shared.Mind;
using Content.Shared.Roles.Components;

namespace Content.Shared._Fish.Antag;

public abstract partial class SharedFishAntagRulesSystem : EntitySystem
{
    [Dependency] private EntityQuery<MindRoleComponent> _mindRoleQuery = default!;

    /// <summary>
    /// Собирает уникальные ключи правил антагонистических ролей разума.
    /// </summary>
    protected List<string> GetMindRuleIds(MindComponent mind)
    {
        var rules = new List<string>();
        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (!_mindRoleQuery.TryComp(role, out var mindRole) || mindRole.AntagPrototype is not { } antagId)
                continue;

            var locId = ProtoMan.Index(antagId).Rules?.Id;
            if (!string.IsNullOrWhiteSpace(locId) && !rules.Contains(locId))
                rules.Add(locId);
        }

        return rules;
    }
}
