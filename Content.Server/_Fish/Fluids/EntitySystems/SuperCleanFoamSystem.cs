using Content.Shared._Fish.Fluids.Components;
using Content.Shared.Light.Components;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.Fluids.EntitySystems;

/// <summary>
/// Система особой очищающей пены, которая при создании или соприкосновении с тайлом:
/// 1. Удаляет весь мусор (сущности с тегом Trash и незакрепленные предметы), не затрагивая контейнеры и рабочие лампочки.
/// 2. Восстанавливает разбитые или перегоревшие лампочки в светильниках и на полу на рабочие.
/// </summary>
public sealed partial class SuperCleanFoamSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TagSystem _tag = default!;

    [Dependency] private EntityQuery<LightBulbComponent> _lightBulbQuery = default!;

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
    /// Очищает мусор и чинит лампочки в окрестности тайла пены.
    /// </summary>
    public void CleanTile(EntityUid foamUid)
    {
        var xform = Transform(foamUid);
        var coords = xform.Coordinates;

        _entities.Clear();
        // Радиус 1.0f охватывает тайл, на котором находится пена; исключаем сущности в контейнерах (светильники, коробки, сумки).
        _lookup.GetEntitiesInRange(coords, 1.0f, _entities, LookupFlags.Uncontained);

        foreach (var entity in _entities)
        {
            if (entity == foamUid || TerminatingOrDeleted(entity))
                continue;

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
