using System.Linq;
using Content.Shared._Fish.Qol;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;

namespace Content.Shared.Materials;

/// <summary>
/// Выгрузка подходящего содержимого сумки в переработчик или рециклер.
/// </summary>
public abstract partial class SharedMaterialReclaimerSystem
{
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;
    [Dependency] private SharedPopupSystem _fishDumpPopup = default!;

    [SubscribeLocalEvent]
    private void OnFishGetDumpableVerb(Entity<MaterialReclaimerComponent> ent, ref GetDumpableVerbEvent args)
    {
        if (!_fishQol.IsEnabled(args.User))
            return;

        args.Verb = Loc.GetString("fish-dump-reclaimer-verb", ("machine", ent.Owner));
    }

    [SubscribeLocalEvent]
    private void OnFishDump(Entity<MaterialReclaimerComponent> ent, ref DumpEvent args)
    {
        if (args.Handled || !_fishQol.IsEnabled(args.User))
            return;

        args.Handled = true;
        args.PlaySound = true;

        if (!CanStart(ent, ent.Comp))
        {
            _fishDumpPopup.PopupEntity(Loc.GetString("fish-dump-reclaimer-unavailable", ("machine", ent.Owner)), ent, args.User);
            return;
        }

        var moved = 0;
        var leftover = 0;
        foreach (var item in args.DumpQueue.ToArray())
        {
            if (TerminatingOrDeleted(item))
                continue;

            if (!CanStart(ent, ent.Comp))
            {
                leftover++;
                continue;
            }

            if (TryStartProcessItem(ent, item, ent.Comp, args.User))
                moved++;
            else
                leftover++;
        }

        if (moved > 0)
        {
            _fishDumpPopup.PopupEntity(
                Loc.GetString("fish-dump-reclaimer-result", ("moved", moved), ("left", leftover)),
                ent,
                args.User);
            return;
        }

        _fishDumpPopup.PopupEntity(Loc.GetString("fish-dump-reclaimer-nothing"), ent, args.User);
    }
}
