using Content.Client.VendingMachines;
using Content.Client.VendingMachines.Components;
using Content.Shared._Fish.Mimic;
using Content.Shared.VendingMachines;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._Fish.Mimic;

/// <summary>
/// Обновляет визуал спрайта мимика на клиенте в соответствии с <see cref="MimicComponent.DisguiseProto"/>.
/// </summary>
public sealed partial class ClientMimicSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MimicComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MimicComponent, AfterAutoHandleStateEvent>(OnHandleState);
    }

    private void OnStartup(Entity<MimicComponent> ent, ref ComponentStartup args)
    {
        UpdateSprite(ent);
    }

    private void OnHandleState(Entity<MimicComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateSprite(ent);
    }

    private void UpdateSprite(Entity<MimicComponent> ent)
    {
        if (ent.Comp.DisguiseProto is not { } protoId)
            return;

        if (!_proto.TryIndex(protoId, out var proto))
            return;

        if (!TryComp<SpriteComponent>(ent, out var sprite)
            || !proto.TryComp<SpriteComponent>(out var otherSprite, _factory))
        {
            return;
        }

        sprite.CopyFrom(otherSprite);

        // Торговые автоматы в прототипе имеют выключенное состояние слоёв — приводим мимика к включённому виду.
        if (proto.TryComp<VendingMachineVisualsComponent>(out var vendingVisuals, _factory))
        {
            var spriteEnt = (ent.Owner, sprite);
            SetVendingLayerState(spriteEnt, VendingMachineVisualLayers.Base, vendingVisuals.OffState);
            SetVendingLayerState(spriteEnt, VendingMachineVisualLayers.BaseUnshaded, vendingVisuals.NormalState);
            SetVendingLayerState(spriteEnt, VendingMachineVisualLayers.Screen, vendingVisuals.ScreenState);
        }
    }

    private void SetVendingLayerState(Entity<SpriteComponent> sprite, VendingMachineVisualLayers layer, string? state)
    {
        if (string.IsNullOrEmpty(state) || !_sprite.LayerExists(sprite.AsNullable(), layer))
            return;

        _sprite.LayerSetVisible(sprite.AsNullable(), layer, true);
        _sprite.LayerSetAutoAnimated(sprite.AsNullable(), layer, true);
        _sprite.LayerSetRsiState(sprite.AsNullable(), layer, state);
    }
}
