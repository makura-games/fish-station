using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Light.Components;
using ItemTogglePointLightComponent = Content.Shared.Light.Components.ItemTogglePointLightComponent;
using Content.Shared.Clothing.Components; // Fish-edit - проверка ToggleClothing на шлемах с ПНВ

namespace Content.Shared.Light.EntitySystems;

/// <summary>
/// Implements the behavior of <see cref="ItemTogglePointLightComponent"/>, causing <see cref="ItemToggledEvent"/>s to
/// enable and disable lights on the entity.
/// </summary>
public sealed partial class ItemTogglePointLightSystem : EntitySystem
{
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedHandheldLightSystem _handheldLight = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ItemTogglePointLightComponent, ItemToggledEvent>(OnLightToggled);
    }

    private void OnLightToggled(Entity<ItemTogglePointLightComponent> ent, ref ItemToggledEvent args)
    {
        // Fish-start - если на предмете есть и фонарик, и ToggleClothing (ПНВ на шлеме), ItemToggle управляет одеждой, а не светом
        if (HasComp<HandheldLightComponent>(ent.Owner) && HasComp<ToggleClothingComponent>(ent.Owner))
            return;
        // Fish-end

        if (!_light.TryGetLight(ent.Owner, out var light))
            return;

        _light.SetEnabled(ent.Owner, args.Activated, comp: light);
        if (TryComp<HandheldLightComponent>(ent.Owner, out var handheldLight))
        {
            _handheldLight.SetActivated(ent.Owner, args.Activated, handheldLight);
        }
    }
}
