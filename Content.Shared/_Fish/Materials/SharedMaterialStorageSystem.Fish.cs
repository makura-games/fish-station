using System.Linq;
using Content.Shared._Fish.Qol;
using Content.Shared.Interaction.Components;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;

namespace Content.Shared.Materials;

/// <summary>
/// Выгрузка подходящих материалов из сумки в хранилище материалов одним действием.
/// </summary>
public abstract partial class SharedMaterialStorageSystem
{
    [Dependency] private FishExperimentalQolSystem _fishQol = default!;
    [Dependency] private SharedPopupSystem _fishDumpPopup = default!;
    [Dependency] private SharedPowerReceiverSystem _fishDumpPower = default!;
    [Dependency] private SharedStackSystem _fishDumpStack = default!;

    private int _fishSilentMaterialInsert;

    [SubscribeLocalEvent]
    private void OnFishGetDumpableVerb(Entity<MaterialStorageComponent> ent, ref GetDumpableVerbEvent args)
    {
        if (!_fishQol.IsEnabled(args.User) || !ent.Comp.InsertOnInteract)
            return;

        args.Verb = Loc.GetString("fish-dump-material-verb", ("machine", ent.Owner));
    }

    [SubscribeLocalEvent]
    private void OnFishDump(Entity<MaterialStorageComponent> ent, ref DumpEvent args)
    {
        if (args.Handled || !_fishQol.IsEnabled(args.User) || !ent.Comp.InsertOnInteract)
            return;

        args.Handled = true;
        args.PlaySound = true;
        DumpStorageIntoMaterialStorage(args.User, ent, args.DumpQueue);
    }

    /// <summary>
    /// Переносит подходящие материалы из очереди выгрузки в машину.
    /// Неподходящие предметы и остатки стеков остаются в сумке.
    /// </summary>
    public void DumpStorageIntoMaterialStorage(EntityUid user, Entity<MaterialStorageComponent> machine, IEnumerable<EntityUid> items)
    {
        var moved = 0;
        var leftover = 0;
        var blocked = 0;

        foreach (var item in items)
        {
            if (TerminatingOrDeleted(item))
                continue;

            if (!TryInsertMaterialFromStorage(user, item, machine, out var units, out var partialBlocked, out var fullyInserted))
            {
                leftover++;
                if (partialBlocked)
                    blocked++;
                continue;
            }

            moved += units;
            if (!fullyInserted)
            {
                leftover++;
                blocked++;
            }
        }

        if (moved > 0)
        {
            _fishDumpPopup.PopupEntity(
                Loc.GetString("fish-dump-material-result", ("moved", moved), ("left", leftover)),
                machine,
                user);
            return;
        }

        var fail = blocked > 0 ? "fish-dump-material-full" : "fish-dump-material-nothing";
        _fishDumpPopup.PopupEntity(Loc.GetString(fail), machine, user);
    }

    /// <summary>
    /// Вставляет предмет или часть стека, если целиком он уже не помещается.
    /// </summary>
    public bool TryInsertMaterialFromStorage(
        EntityUid user,
        EntityUid toInsert,
        Entity<MaterialStorageComponent> machine,
        out int unitsMoved,
        out bool blockedByCapacity,
        out bool fullyInserted)
    {
        unitsMoved = 0;
        blockedByCapacity = false;
        fullyInserted = false;

        if (!HasComp<MaterialComponent>(toInsert) || !TryComp<PhysicalCompositionComponent>(toInsert, out var composition))
            return false;

        if (_whitelistSystem.IsWhitelistFail(machine.Comp.Whitelist, toInsert) || HasComp<UnremoveableComponent>(toInsert))
            return false;

        // Питание проверяется до полной вставки: иначе клиент предсказывает успех на обесточенной машине.
        if (!HasMaterialInsertPower(machine))
            return false;

        var count = _fishDumpStack.GetCount(toInsert);
        if (TryInsertMaterialEntitySilent(user, toInsert, machine, machine.Comp))
        {
            unitsMoved = count;
            fullyInserted = true;
            return true;
        }

        if (!TryComp<StackComponent>(toInsert, out var stack) || count <= 1)
        {
            blockedByCapacity = !CanInsertMaterialUnits(machine, composition, 1);
            return false;
        }

        var fit = GetFittingMaterialUnits(machine, composition, count);
        if (fit <= 0)
        {
            blockedByCapacity = true;
            return false;
        }

        if (fit >= count)
            return false;

        // Частичная загрузка стека без спавна новой сущности, чтобы клиент и сервер совпали.
        _fishDumpStack.SetCount((toInsert, stack), count - fit);
        foreach (var (mat, vol) in composition.MaterialComposition)
            TryChangeMaterialAmount(machine, mat, vol * fit, machine.Comp);

        BeginMaterialInsertVisual(machine, composition);
        if (TryComp<MaterialComponent>(toInsert, out var material))
        {
            var ev = new MaterialEntityInsertedEvent(material);
            RaiseLocalEvent(machine, ref ev);
        }

        NotifyPartialMaterialInsert(user, toInsert, machine, fit);
        unitsMoved = fit;
        blockedByCapacity = true;
        return true;
    }

    /// <summary>
    /// Вставляет материал без звука и попапа на каждый предмет. Массовая выгрузка показывает одно уведомление.
    /// </summary>
    public bool TryInsertMaterialEntitySilent(
        EntityUid user,
        EntityUid toInsert,
        EntityUid receiver,
        MaterialStorageComponent? storage = null,
        MaterialComponent? material = null,
        PhysicalCompositionComponent? composition = null)
    {
        _fishSilentMaterialInsert++;
        try
        {
            return TryInsertMaterialEntity(user, toInsert, receiver, storage, material, composition);
        }
        finally
        {
            _fishSilentMaterialInsert--;
        }
    }

    /// <summary>
    /// Проверяет, что текущая вставка идёт из тихой массовой выгрузки.
    /// </summary>
    protected bool IsFishSilentMaterialInsert()
    {
        return _fishSilentMaterialInsert > 0;
    }

    /// <summary>
    /// Сервер пишет звук и лог частичной вставки. Клиент этот шаг не выполняет.
    /// </summary>
    protected virtual void NotifyPartialMaterialInsert(
        EntityUid user,
        EntityUid toInsert,
        Entity<MaterialStorageComponent> machine,
        int unitsMoved)
    {
    }

    /// <summary>
    /// Питание проверяется и на клиенте, чтобы попап выгрузки не расходился с сервером.
    /// </summary>
    protected virtual bool HasMaterialInsertPower(EntityUid receiver)
    {
        return _fishDumpPower.IsPowered(receiver);
    }

    private bool CanInsertMaterialUnits(Entity<MaterialStorageComponent> machine, PhysicalCompositionComponent composition, int units)
    {
        var total = 0;
        foreach (var (mat, vol) in composition.MaterialComposition)
        {
            if (!CanChangeMaterialAmount(machine, mat, vol * units, machine.Comp))
                return false;
            total += vol * units;
        }

        return CanTakeVolume(machine, total, machine.Comp, localOnly: true);
    }

    private int GetFittingMaterialUnits(Entity<MaterialStorageComponent> machine, PhysicalCompositionComponent composition, int count)
    {
        for (var units = count - 1; units >= 1; units--)
        {
            if (CanInsertMaterialUnits(machine, composition, units))
                return units;
        }

        return 0;
    }

    private void BeginMaterialInsertVisual(Entity<MaterialStorageComponent> machine, PhysicalCompositionComponent composition)
    {
        var insertingComp = EnsureComp<InsertingMaterialStorageComponent>(machine);
        insertingComp.EndTime = _timing.CurTime + machine.Comp.InsertionTime;
        if (!machine.Comp.IgnoreColor && composition.MaterialComposition.Count > 0)
        {
            ProtoMan.TryIndex(composition.MaterialComposition.Keys.First(), out var lastMat);
            insertingComp.MaterialColor = lastMat?.Color;
        }

        _appearance.SetData(machine, MaterialStorageVisuals.Inserting, true);
        Dirty(machine, insertingComp);
    }
}
