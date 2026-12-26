using System.Linq;
using System.Numerics;
using Content.Shared._Fish.Qol;
using Content.Shared.Interaction.Components;
using Content.Shared.Placeable;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Whitelist;

namespace Content.Shared._Fish.Storage;

/// <summary>
/// Выгрузка сумки прямо внутрь открытого ящика или шкафа.
/// </summary>
public sealed partial class FishEntityStorageDumpSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        // Подпись ставится после PlaceableSurface, иначе открытый ящик показывает высыпание на поверхность.
        SubscribeLocalEvent<EntityStorageComponent, GetDumpableVerbEvent>(OnGetDumpableVerb, after: [typeof(PlaceableSurfaceSystem)]);
        SubscribeLocalEvent<EntityStorageComponent, DumpEvent>(OnDump, before: [typeof(PlaceableSurfaceSystem)]);
    }

    private void OnGetDumpableVerb(Entity<EntityStorageComponent> ent, ref GetDumpableVerbEvent args)
    {
        if (!_fishQol.IsEnabled(args.User) || !_entityStorage.IsOpen(ent, ent.Comp))
            return;

        args.Verb = Loc.GetString("fish-dump-entity-storage-verb", ("container", ent.Owner));
    }

    private void OnDump(Entity<EntityStorageComponent> ent, ref DumpEvent args)
    {
        if (args.Handled || !_fishQol.IsEnabled(args.User) || !_entityStorage.IsOpen(ent, ent.Comp))
            return;

        args.Handled = true;
        args.PlaySound = true;

        var moved = 0;
        var leftover = 0;
        foreach (var item in args.DumpQueue.ToArray())
        {
            if (CanDumpIntoOpenEntityStorage(item, ent) && _entityStorage.AddToContents(item, ent, ent.Comp))
                moved++;
            else
                leftover++;
        }

        if (moved > 0)
        {
            _popup.PopupEntity(
                Loc.GetString("fish-dump-entity-storage-result", ("moved", moved), ("left", leftover)),
                ent,
                args.User);
            return;
        }

        _popup.PopupEntity(Loc.GetString("fish-dump-entity-storage-nothing"), ent, args.User);
    }

    /// <summary>
    /// Открытый ящик в CanInsert пропускает размер и фильтры, поэтому выгрузка проверяет их отдельно.
    /// Вместимость при открытом ящике не проверяется: предметы пока не кладутся в Contents.
    /// </summary>
    private bool CanDumpIntoOpenEntityStorage(EntityUid item, Entity<EntityStorageComponent> storage)
    {
        if (HasComp<UnremoveableComponent>(item))
            return false;

        var aabb = _lookup.GetAABBNoContainer(item, Vector2.Zero, 0);
        if (storage.Comp.MaxSize < aabb.Size.X || storage.Comp.MaxSize < aabb.Size.Y)
            return false;

        var attemptEvent = new InsertIntoEntityStorageAttemptEvent(storage.Comp.Contents, item);
        RaiseLocalEvent(item, ref attemptEvent);
        if (attemptEvent.Cancelled)
            return false;

        var containerAttemptEvent = new EntityStorageInsertedIntoAttemptEvent(storage.Comp.Contents, item);
        RaiseLocalEvent(storage, ref containerAttemptEvent);
        if (containerAttemptEvent.Cancelled)
            return false;

        return _whitelist.CheckBoth(item, storage.Comp.Blacklist, storage.Comp.Whitelist);
    }
}
