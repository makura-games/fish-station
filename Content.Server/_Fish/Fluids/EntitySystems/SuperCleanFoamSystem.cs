using Content.Server.Light.EntitySystems;
using Content.Shared._Fish.Fluids.Components;
using Content.Shared.Light.Components;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.Fluids.EntitySystems;

/// <summary>
/// Система особой очищающей пены, которая при создании или соприкосновении с тайлом:
/// 1. Удаляет мусор (незакреплённые сущности с тегом Trash), не затрагивая контейнеры и рабочие лампочки.
/// 2. Убирает разбитые или перегоревшие лампочки из светильников.
/// </summary>
public sealed partial class SuperCleanFoamSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PoweredLightSystem _poweredLight = default!;
    [Dependency] private TagSystem _tag = default!;

    [Dependency] private EntityQuery<LightBulbComponent> _lightBulbQuery = default!;
    [Dependency] private EntityQuery<PoweredLightComponent> _poweredLightQuery = default!;

    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";

    private readonly HashSet<EntityUid> _entities = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SuperCleanFoamComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<SuperCleanFoamComponent> ent, ref MapInitEvent args)
    {
        CleanTile(ent);
    }

    /// <summary>
    /// Очищает мусор на тайле и убирает неисправные лампочки из светильников.
    /// </summary>
    public void CleanTile(EntityUid foamUid)
    {
        var xform = Transform(foamUid);
        var coords = xform.Coordinates;

        _entities.Clear();
        // Радиус 1.0f охватывает тайл, на котором находится пена; исключаем сущности в контейнерах (коробки, сумки и т.д.).
        _lookup.GetEntitiesInRange(coords, 1.0f, _entities, LookupFlags.Uncontained);

        foreach (var entity in _entities)
        {
            if (entity == foamUid || TerminatingOrDeleted(entity))
                continue;

            // Удаляем сломанные и перегоревшие лампы внутри светильников, оставляя рабочие.
            if (_poweredLightQuery.TryComp(entity, out var poweredLight))
            {
                var containedBulb = _poweredLight.GetBulb(entity, poweredLight);
                if (containedBulb != null
                    && _lightBulbQuery.TryComp(containedBulb.Value, out var containedBulbComp)
                    && containedBulbComp.State != LightBulbState.Normal
                    && _poweredLight.EjectBulb(entity, light: poweredLight) is { } ejectedBulb)
                {
                    QueueDel(ejectedBulb);
                }

                continue;
            }

            // Удаление мусора (тег Trash, незакрепленный мусор, автоматически собираемый мешком)
            if (!_tag.HasTag(entity, TrashTag))
                continue;

            // Рабочие лампочки также имеют тег Trash, поэтому не удаляем их.
            if (_lightBulbQuery.TryComp(entity, out var bulb) && bulb.State == LightBulbState.Normal)
                continue;

            var targetXform = Transform(entity);
            if (!targetXform.Anchored)
                QueueDel(entity);
        }
    }
}
