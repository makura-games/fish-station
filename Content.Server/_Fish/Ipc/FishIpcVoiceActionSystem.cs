using Content.Shared._Fish.Ipc;
using Content.Shared._Fish.Ipc.Modules;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Actions;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.Ipc;

/// <summary>
/// Страховка кнопки смены голоса КПБ: если действие пропало, выдаёт его снова и не плодит дубликаты.
/// </summary>
public sealed partial class FishIpcVoiceActionSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ActionContainerSystem _actionContainer = default!;

    private static readonly EntProtoId VoiceAction = "ActionChangeBorgVoice";

    private readonly HashSet<EntityUid> _pending = new();

    public override void Initialize()
    {
        base.Initialize();

        // ActionGrant выдаёт действие на своём MapInit, поэтому проверяем на следующем тике.
        // MapInit на FishIpc уже занят FishIpcRadioSystem, поэтому слушаем хост модулей.
        SubscribeLocalEvent<FishIpcModuleHostComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<FishIpcComponent, PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<FishIpcComponent, FishIpcAnomalyRemovedEvent>(OnAnomalyRemoved);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_pending.Count == 0)
            return;

        foreach (var uid in _pending)
            EnsureVoiceAction(uid);

        _pending.Clear();
    }

    private void OnMapInit(Entity<FishIpcModuleHostComponent> ent, ref MapInitEvent args)
    {
        _pending.Add(ent.Owner);
    }

    private void OnPlayerAttached(Entity<FishIpcComponent> ent, ref PlayerAttachedEvent args)
    {
        EnsureVoiceAction(ent.Owner);
    }

    private void OnAnomalyRemoved(Entity<FishIpcComponent> ent, ref FishIpcAnomalyRemovedEvent args)
    {
        EnsureVoiceAction(ent.Owner);
    }

    /// <summary>
    /// Выдаёт ActionChangeBorgVoice, если у КПБ есть BorgVoice и действия ещё нет.
    /// </summary>
    private void EnsureVoiceAction(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (!HasComp<FishIpcComponent>(uid) || !HasComp<BorgVoiceComponent>(uid))
            return;

        if (_actionContainer.HasAction(uid, VoiceAction))
            return;

        _actions.AddAction(uid, VoiceAction);
    }
}
