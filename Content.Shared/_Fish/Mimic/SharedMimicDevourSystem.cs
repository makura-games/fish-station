using Content.Shared.Devour;
using Content.Shared.Devour.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Containers;

namespace Content.Shared._Fish.Mimic;

/// <summary>
/// Ограничивает способность пожирания мимиков только мёртвыми целями (трупами) вне желудка,
/// чтобы мимик не проглатывал живых игроков в критическом состоянии и не лечился повторно уже проглоченным трупом.
/// </summary>
public sealed partial class SharedMimicDevourSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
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
    /// Проверяет, допустимо ли мимику пожирать указанную цель: живые, критические и уже находящиеся в желудке существа отклоняются.
    /// </summary>
    public bool CanDevourTarget(Entity<MimicComponent?> ent, EntityUid target, bool quiet = false)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (_container.TryGetContainer(ent.Owner, DevourerComponent.StomachContainerId, out var stomach)
            && stomach.Contains(target))
        {
            return false;
        }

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
