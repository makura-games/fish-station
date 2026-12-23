using Content.Shared.Devour;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;

namespace Content.Shared._Fish.Mimic;

/// <summary>
/// Ограничивает способность пожирания мимиков только мёртвыми целями (трупами),
/// чтобы мимик не удалял живых игроков в критическом состоянии.
/// </summary>
public sealed partial class SharedMimicDevourSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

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

        if (!TryComp<MobStateComponent>(args.Target, out var targetState)
            || targetState.CurrentState == MobState.Dead)
        {
            return;
        }

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("devour-action-popup-message-fail-target-alive"), ent.Owner, ent.Owner);
    }

    private void OnDevourDoAfter(Entity<MimicComponent> ent, ref DevourDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Args.Target is not { } target)
            return;

        if (TryComp<MobStateComponent>(target, out var targetState) && targetState.CurrentState != MobState.Dead)
            args.Handled = true;
    }
}
