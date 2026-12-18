using Content.Server.Chat.Systems;
using Content.Shared._Fish.Silicons.Bots.Components;
using Content.Shared.Chat;
using Content.Shared.CombatMode;
using Content.Shared.Emag.Systems;
using Content.Shared.Toggleable;

namespace Content.Server._Fish.Silicons.Bots;

/// <summary>
/// Fish: обработка EMAG для Бипски. Помечает событие обработанным (как HugBot),
/// чтобы EmagSystem добавил EmaggedComponent и списал заряд, а при первом EMAG
/// произносит секретную фразу. Секретная фраза отдельна от обычного пула датасета
/// и не входит в FishBeepskyPhrases, поэтому не звучит при обычном патруле.
/// </summary>
public sealed partial class FishBeepskyServerSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishBeepskyComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<FishBeepskyComponent, CombatModeChangedEvent>(OnCombatModeChanged);
    }

    private void OnEmagged(Entity<FishBeepskyComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction) ||
            _emag.CheckFlag(ent, EmagType.Interaction))
            return;

        _chat.TrySendInGameICMessage(
            ent,
            Loc.GetString("fish-beepsky-secret-phrase"),
            InGameICChatType.Speak,
            hideChat: false);

        args.Handled = true;
    }

    private void OnCombatModeChanged(Entity<FishBeepskyComponent> ent, ref CombatModeChangedEvent args)
    {
        _appearance.SetData(ent.Owner, ToggleableVisuals.Enabled, args.IsInCombatMode);
    }

}
