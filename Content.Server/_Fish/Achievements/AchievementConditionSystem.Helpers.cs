using System.Threading.Tasks;
using Content.Shared._Fish.Achievements;
using Content.Shared.Tag;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.Achievements;

public sealed partial class AchievementConditionSystem
{
    private static readonly ProtoId<TagPrototype> NpcBossTag = "NpcBoss";

    private string? GetPrototypeId(EntityUid uid)
    {
        return MetaData(uid).EntityPrototype?.ID;
    }

    private AchievementTriggerContext WithPrototype(AchievementTriggerContext ctx, EntityUid entity)
    {
        return ctx with { EntityPrototypeId = GetPrototypeId(entity) };
    }

    private AchievementTriggerContext WithVerifiedTag(AchievementTriggerContext ctx, string tagId)
    {
        return ctx with { VerifiedTag = tagId };
    }

    private async Task ContributeSafeAsync(
        ICommonSession session,
        string conditionKey,
        AchievementTriggerContext context = default,
        string? handlerName = null)
    {
        try
        {
            await _achievements.ContributeAsync(session, conditionKey, context);
        }
        catch (Exception ex)
        {
            Log.Error($"Unhandled exception in achievement handler {handlerName ?? conditionKey}: {ex}");
        }
    }

    private async Task ContributeBatchSafeAsync(
        IReadOnlyList<PendingAchievementContribution> contributions,
        string handlerName)
    {
        try
        {
            for (var i = 0; i < contributions.Count; i++)
            {
                var item = contributions[i];
                await _achievements.ContributeAsync(item.Session, item.ConditionKey, item.Context);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"Unhandled exception in achievement handler {handlerName}: {ex}");
        }
    }

    private readonly record struct PendingAchievementContribution(
        ICommonSession Session,
        string ConditionKey,
        AchievementTriggerContext Context);
}
