using Content.Shared._Fish.Ipc;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Actions;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Fish.Ipc;

/// <summary>
/// Выдаёт КПБ кнопку смены голоса. Действие не висит на ActionGrant,
/// поэтому замена этого компонента аномалией кнопку не снимает.
/// </summary>
public sealed partial class FishIpcVoiceActionSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ActionContainerSystem _actionContainer = default!;

    private static readonly EntProtoId VoiceAction = "ActionChangeBorgVoice";

    public override void Initialize()
    {
        base.Initialize();

        // ComponentStartup покрывает и спавн, и загрузку сохранённого КПБ.
        SubscribeLocalEvent<FishIpcComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FishIpcComponent, PlayerAttachedEvent>(OnPlayerAttached);
    }

    private void OnStartup(Entity<FishIpcComponent> ent, ref ComponentStartup args)
    {
        EnsureVoiceAction(ent.Owner);
    }

    private void OnPlayerAttached(Entity<FishIpcComponent> ent, ref PlayerAttachedEvent args)
    {
        EnsureVoiceAction(ent.Owner);
    }

    /// <summary>
    /// Выдаёт ActionChangeBorgVoice, если у КПБ есть BorgVoice и действия ещё нет.
    /// </summary>
    private void EnsureVoiceAction(EntityUid uid)
    {
        if (!HasComp<BorgVoiceComponent>(uid))
            return;

        if (_actionContainer.HasAction(uid, VoiceAction))
            return;

        _actions.AddAction(uid, VoiceAction);
    }
}
