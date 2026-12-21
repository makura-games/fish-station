using System.Linq;
using Content.Shared._Fish.Qol;
using Content.Shared.Placeable;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;

namespace Content.Shared._Fish.Storage;

/// <summary>
/// Выгрузка сумки прямо внутрь открытого ящика или шкафа.
/// </summary>
public sealed partial class FishEntityStorageDumpSystem : EntitySystem
{
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntityStorageComponent, GetDumpableVerbEvent>(OnGetDumpableVerb, before: [typeof(PlaceableSurfaceSystem)]);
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
            if (_entityStorage.CanInsert(item, ent, ent.Comp) && _entityStorage.AddToContents(item, ent, ent.Comp))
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
}
