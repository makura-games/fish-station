using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared._Fish.NPC;

namespace Content.Server._Fish.Salvage;

/// <summary>
/// Правила для мобов экспедиции: они замечают игроков издалека.
/// </summary>
public sealed partial class ExpeditionMobSystem : EntitySystem
{
    [Dependency] private IEntityManager _entManager = default!;

    /// <summary>
    /// Во сколько раз увеличиваются радиусы обзора и агра мобов экспедиции.
    /// </summary>
    public const float RadiusMultiplier = 1.5f;

    /// <summary>
    /// Радиус, выше которого множитель уже не применяется: у пиратов радиусы и так большие.
    /// </summary>
    public const float RadiusCap = 35f;

    private const string VisionRadiusKey = "VisionRadius";
    private const string AggroVisionRadiusKey = "AggroVisionRadius";

    /// <summary>
    /// Увеличивает радиусы обзора и агра у всех мобов с ИИ на карте экспедиции, чтобы они замечали игроков издалека
    /// и сразу атаковали, а не стояли на месте.
    /// Вызывать нужно один раз, после того как все мобы появились. Карта в этот момент ещё на паузе,
    /// поэтому перебираем в том числе приостановленные сущности.
    /// </summary>
    public void BoostMobVision(EntityUid mapUid)
    {
        var query = AllEntityQuery<HTNComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var htn, out var xform))
        {
            if (xform.MapUid != mapUid)
                continue;

            ScaleRadius(htn.Blackboard, VisionRadiusKey);
            ScaleRadius(htn.Blackboard, AggroVisionRadiusKey);

            // Fish-start: тот же буст обзора для нового мозга отряда
            if (TryComp<FishNpcBrainComponent>(uid, out var brain) && !brain.ExpeditionVisionBoosted)
            {
                brain.VisionRadius = ScaleValue(brain.VisionRadius);
                brain.AggroVisionRadius = ScaleValue(brain.AggroVisionRadius);
                brain.ExpeditionVisionBoosted = true;
            }
            // Fish-end
        }
    }

    /// <summary>
    /// Умножает радиус на <see cref="RadiusMultiplier"/>, не поднимая его выше <see cref="RadiusCap"/>
    /// (если радиус уже больше предела, он остаётся прежним).
    /// </summary>
    private void ScaleRadius(NPCBlackboard blackboard, string key)
    {
        var radius = blackboard.GetValueOrDefault<float>(key, _entManager);
        blackboard.SetValue(key, ScaleValue(radius));
    }

    private static float ScaleValue(float radius)
    {
        return MathF.Min(radius * RadiusMultiplier, MathF.Max(radius, RadiusCap));
    }
}
