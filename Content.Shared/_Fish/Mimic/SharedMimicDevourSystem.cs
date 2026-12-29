using Content.Shared.Devour;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;

namespace Content.Shared._Fish.Mimic;

/// <summary>
/// Ограничивает способность пожирания мимиков только мёртвыми целями (трупами),
/// чтобы мимик не проглатывал живых игроков в критическом состоянии.
/// </summary>
public sealed partial class SharedMimicDevourSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MimicComponent, DevourActionEvent>(OnDevourAction, before: [typeof(DevourSystem)]);
        SubscribeLocalEvent<MimicComponent, DevourDoAfterEvent>(OnDevourDoAfter, before: [typeof(DevourSystem)]);
    }

    private void OnDevourAction(Entity<MimicComponent> ent, ref DevourActionEvent args)
    {
        if (args.Handled)
            return;

        if (CanDevourTarget(ent.AsNullable(), args.Target))
            return;

        args.Handled = true;
    }

    private void OnDevourDoAfter(Entity<MimicComponent> ent, ref DevourDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Args.Target is not { } target)
            return;

        if (TerminatingOrDeleted(target) || !CanDevourTarget(ent.AsNullable(), target, quiet: true))
            args.Handled = true;
    }

    /// <summary>
    /// Проверяет, допустимо ли мимику пожирать указанную цель: живые и критические существа отклоняются.
    /// </summary>
    public bool CanDevourTarget(Entity<MimicComponent?> ent, EntityUid target, bool quiet = false)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return true;

        if (!_mobStateQuery.TryComp(target, out var targetState)
            || targetState.CurrentState == MobState.Dead)
        {
            return true;
        }

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("devour-action-popup-message-fail-target-alive"), ent.Owner, ent.Owner);

        return false;
    }
}
