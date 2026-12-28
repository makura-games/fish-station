using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;

namespace Content.Shared._Fish.Spider;

/// <summary>
/// Обрабатывает пожрание трупов гуманоидов пауками с переносом сытости и жажды.
/// </summary>
public sealed partial class FishSpiderDevourSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SatiationSystem _satiation = default!;

    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<SatiationComponent> _satiationQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FishSpiderDevourComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<FishSpiderDevourComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<FishSpiderDevourComponent, FishSpiderDevourActionEvent>(OnDevourAction);
        SubscribeLocalEvent<FishSpiderDevourComponent, DoAfterAttemptEvent<FishSpiderDevourDoAfterEvent>>(OnDevourAttempt);
        SubscribeLocalEvent<FishSpiderDevourComponent, FishSpiderDevourDoAfterEvent>(OnDevourDoAfter);
    }

    private void OnMapInit(Entity<FishSpiderDevourComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);
        Dirty(ent);
    }

    private void OnShutdown(Entity<FishSpiderDevourComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnDevourAction(Entity<FishSpiderDevourComponent> ent, ref FishSpiderDevourActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryStartDevour(ent, args.Target))
            args.Handled = true;
    }

    private void OnDevourAttempt(Entity<FishSpiderDevourComponent> ent, ref DoAfterAttemptEvent<FishSpiderDevourDoAfterEvent> args)
    {
        if (args.DoAfter.Args.Target is not { } target || !CanDevour(ent, target, quiet: true))
            args.Cancel();
    }

    private void OnDevourDoAfter(Entity<FishSpiderDevourComponent> ent, ref FishSpiderDevourDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Deleted || args.Target is not { } target)
        {
            args.Repeat = false;
            return;
        }

        if (TryDevourTick(ent, target, out var canContinue))
        {
            args.Repeat = canContinue;
            args.Handled = true;
        }
        else
        {
            args.Repeat = false;
        }
    }

    /// <summary>
    /// Запускает повторяемый процесс пожрания трупа гуманоида.
    /// </summary>
    public bool TryStartDevour(Entity<FishSpiderDevourComponent> ent, EntityUid target)
    {
        if (!CanDevour(ent, target))
            return false;

        var doAfterArgs = new DoAfterArgs(EntityManager, ent, ent.Comp.DevourInterval, new FishSpiderDevourDoAfterEvent(), ent, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            BlockDuplicate = true,
            CancelDuplicate = true,
            AttemptFrequency = AttemptFrequency.EveryTick,
        };

        return _doAfter.TryStartDoAfter(doAfterArgs);
    }

    /// <summary>
    /// Выполняет один тик высасывания: списывает у цели по <see cref="FishSpiderDevourComponent.TargetDrainAmount"/>
    /// голода и жажды и восполняет пауку <see cref="FishSpiderDevourComponent.HungerGainAmount"/> голода
    /// и <see cref="FishSpiderDevourComponent.ThirstGainAmount"/> жажды.
    /// </summary>
    public bool TryDevourTick(Entity<FishSpiderDevourComponent> ent, EntityUid target, out bool canContinue)
    {
        canContinue = false;

        if (!CanDevour(ent, target))
            return false;

        if (!_satiationQuery.TryComp(target, out var targetSatiation))
            return false;

        var drain = ent.Comp.TargetDrainAmount;
        var targetHunger = _satiation.GetValueOrNull((target, targetSatiation), SatiationSystem.Hunger) ?? 0f;
        var targetThirst = _satiation.GetValueOrNull((target, targetSatiation), SatiationSystem.Thirst) ?? 0f;

        if (targetHunger < drain || targetThirst < drain)
            return false;

        _satiation.ModifyValue((target, targetSatiation), SatiationSystem.Hunger, -drain);
        _satiation.ModifyValue((target, targetSatiation), SatiationSystem.Thirst, -drain);

        if (_satiationQuery.TryComp(ent, out var spiderSatiation))
        {
            if (ent.Comp.HungerGainAmount > 0f)
                _satiation.ModifyValue((ent, spiderSatiation), SatiationSystem.Hunger, ent.Comp.HungerGainAmount);

            if (ent.Comp.ThirstGainAmount > 0f)
                _satiation.ModifyValue((ent, spiderSatiation), SatiationSystem.Thirst, ent.Comp.ThirstGainAmount);
        }

        if (ent.Comp.DevourSound != null)
            _audio.PlayPredicted(ent.Comp.DevourSound, target, ent);

        var remainingHunger = targetHunger - drain;
        var remainingThirst = targetThirst - drain;
        canContinue = remainingHunger >= drain && remainingThirst >= drain;

        if (!canContinue)
            _popup.PopupEntity(Loc.GetString("fish-spider-devour-finished"), ent, ent);

        return true;
    }

    /// <summary>
    /// Проверяет, может ли паук высасывать питательные элементы из цели:
    /// цель должна быть мёртвым гуманоидом, у которого голод и жажда не меньше <see cref="FishSpiderDevourComponent.TargetDrainAmount"/>.
    /// </summary>
    public bool CanDevour(Entity<FishSpiderDevourComponent> ent, EntityUid target, bool quiet = false)
    {
        if (target == ent.Owner || !_humanoidQuery.HasComp(target))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-spider-devour-not-humanoid"), ent, ent);
            return false;
        }

        if (!_mobStateQuery.TryComp(target, out var mobState) || !_mobState.IsDead(target, mobState))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-spider-devour-not-dead"), ent, ent);
            return false;
        }

        if (!_satiationQuery.TryComp(target, out var targetSatiation))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-spider-devour-empty"), ent, ent);
            return false;
        }

        var targetHunger = _satiation.GetValueOrNull((target, targetSatiation), SatiationSystem.Hunger) ?? 0f;
        var targetThirst = _satiation.GetValueOrNull((target, targetSatiation), SatiationSystem.Thirst) ?? 0f;
        if (targetHunger < ent.Comp.TargetDrainAmount || targetThirst < ent.Comp.TargetDrainAmount)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("fish-spider-devour-empty"), ent, ent);
            return false;
        }

        return true;
    }
}
