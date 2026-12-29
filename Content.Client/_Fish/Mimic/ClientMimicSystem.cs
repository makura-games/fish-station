using Content.Client.Atmos.Components;
using Content.Client.Atmos.EntitySystems;
using Content.Client.Lock.Visualizers;
using Content.Client.Storage.Visualizers;
using Content.Client.VendingMachines;
using Content.Client.VendingMachines.Components;
using Content.Client.Wires;
using Content.Client.Wires.Visualizers;
using Content.Shared._Fish.Mimic;
using Content.Shared.Atmos;
using Content.Shared.Labels;
using Content.Shared.Tools.Components;
using Content.Shared.VendingMachines;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Fish.Mimic;

/// <summary>
/// Обновляет визуал спрайта мимика на клиенте в соответствии с <see cref="MimicComponent.DisguiseProto"/>.
/// </summary>
public sealed partial class ClientMimicSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<AppearanceComponent> _appearanceQuery = default!;
    [Dependency] private EntityQuery<FireVisualsComponent> _fireVisualsQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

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

        if (!_spriteQuery.TryComp(ent, out var sprite)
            || !proto.TryComp<SpriteComponent>(out var otherSprite, _factory))
        {
            return;
        }

        sprite.CopyFrom(otherSprite);

        Entity<SpriteComponent> spriteEnt = (ent.Owner, sprite);

        // Торговые автоматы в прототипе имеют выключенное состояние слоёв — приводим мимика к включённому виду.
        if (proto.TryComp<VendingMachineVisualsComponent>(out var vendingVisuals, _factory))
        {
            SetVendingLayerState(spriteEnt, VendingMachineVisualLayers.Base, vendingVisuals.OffState);
            SetVendingLayerState(spriteEnt, VendingMachineVisualLayers.BaseUnshaded, vendingVisuals.NormalState);
            SetVendingLayerState(spriteEnt, VendingMachineVisualLayers.Screen, vendingVisuals.ScreenState);
        }

        // Закрываем панель обслуживания проводов, чтобы замаскированный автомат не выглядел вскрытым.
        if (proto.TryComp<WiresVisualsComponent>(out var wiresVisuals, _factory)
            && _sprite.LayerExists(spriteEnt.AsNullable(), WiresVisualLayers.MaintenancePanel))
        {
            _sprite.LayerSetVisible(spriteEnt.AsNullable(), WiresVisualLayers.MaintenancePanel, wiresVisuals.VisibleWhenClosed);
        }

        // Шкафы и ящики задают свои цвета и дверцы через EntityStorageVisuals в закрытом состоянии.
        if (proto.TryComp<EntityStorageVisualsComponent>(out var storageVisuals, _factory))
        {
            ApplyClosedStorageVisuals(spriteEnt, storageVisuals);
        }

        // Мимик маскируется только под незапертые шкафы и защищённые ящики — отображаем открытый индикатор замка.
        if (proto.TryComp<LockVisualsComponent>(out var lockVisuals, _factory)
            && _sprite.LayerExists(spriteEnt.AsNullable(), LockVisualLayers.Lock))
        {
            ApplyUnlockedLockVisuals(spriteEnt, lockVisuals);
        }

        // Прячем слои бумажной этикетки и сварки, которые в прототипах не всегда скрыты по умолчанию.
        if (_sprite.LayerExists(spriteEnt.AsNullable(), PaperLabelVisuals.Layer))
            _sprite.LayerSetVisible(spriteEnt.AsNullable(), PaperLabelVisuals.Layer, false);

        if (_sprite.LayerExists(spriteEnt.AsNullable(), WeldableLayers.BaseWelded))
            _sprite.LayerSetVisible(spriteEnt.AsNullable(), WeldableLayers.BaseWelded, false);

        // Восстанавливаем слой огня, затёртый CopyFrom, чтобы горящий замаскированный мимик оставался видимым.
        RestoreFireLayer(spriteEnt);
    }

    private void SetVendingLayerState(Entity<SpriteComponent> sprite, VendingMachineVisualLayers layer, string? state)
    {
        if (string.IsNullOrEmpty(state) || !_sprite.LayerExists(sprite.AsNullable(), layer))
            return;

        _sprite.LayerSetVisible(sprite.AsNullable(), layer, true);
        _sprite.LayerSetAutoAnimated(sprite.AsNullable(), layer, true);
        _sprite.LayerSetRsiState(sprite.AsNullable(), layer, state);
    }

    private void ApplyClosedStorageVisuals(Entity<SpriteComponent> sprite, EntityStorageVisualsComponent visuals)
    {
        if (visuals.ClosedDrawDepth != null)
            _sprite.SetDrawDepth(sprite.AsNullable(), visuals.ClosedDrawDepth.Value);

        if (!string.IsNullOrEmpty(visuals.StateBaseClosed)
            && _sprite.LayerExists(sprite.AsNullable(), StorageVisualLayers.Base))
        {
            _sprite.LayerSetRsiState(sprite.AsNullable(), StorageVisualLayers.Base, visuals.StateBaseClosed);
        }

        if (!_sprite.LayerExists(sprite.AsNullable(), StorageVisualLayers.Door))
            return;

        if (!string.IsNullOrEmpty(visuals.StateDoorClosed))
        {
            _sprite.LayerSetRsiState(sprite.AsNullable(), StorageVisualLayers.Door, visuals.StateDoorClosed);
            _sprite.LayerSetVisible(sprite.AsNullable(), StorageVisualLayers.Door, true);
        }
        else
        {
            _sprite.LayerSetVisible(sprite.AsNullable(), StorageVisualLayers.Door, false);
        }
    }

    private void ApplyUnlockedLockVisuals(Entity<SpriteComponent> sprite, LockVisualsComponent visuals)
    {
        var hasUnlockedState = !string.IsNullOrEmpty(visuals.StateUnlocked)
            && sprite.Comp.BaseRSI?.TryGetState(visuals.StateUnlocked, out _) == true;

        if (hasUnlockedState)
        {
            _sprite.LayerSetVisible(sprite.AsNullable(), LockVisualLayers.Lock, true);
            _sprite.LayerSetRsiState(sprite.AsNullable(), LockVisualLayers.Lock, visuals.StateUnlocked!);
        }
        else
        {
            _sprite.LayerSetVisible(sprite.AsNullable(), LockVisualLayers.Lock, false);
        }
    }

    private void RestoreFireLayer(Entity<SpriteComponent> sprite)
    {
        if (!_fireVisualsQuery.TryComp(sprite.Owner, out var fireVisuals))
            return;

        if (!_sprite.LayerExists(sprite.AsNullable(), FireVisualLayers.Fire))
        {
            _sprite.LayerMapReserve(sprite.AsNullable(), FireVisualLayers.Fire);
            _sprite.LayerSetVisible(sprite.AsNullable(), FireVisualLayers.Fire, false);
            sprite.Comp.LayerSetShader(FireVisualLayers.Fire, "unshaded");
            if (fireVisuals.Sprite != null)
                _sprite.LayerSetRsi(sprite.AsNullable(), FireVisualLayers.Fire, new ResPath(fireVisuals.Sprite));
        }

        if (_appearanceQuery.TryComp(sprite.Owner, out var appearance))
            _appearance.OnChangeData(sprite.Owner, sprite.Comp, appearance);
    }
}
