using Content.Server.Chat.Systems;
using Content.Shared._Fish.Silicons.Bots.Components;
using Content.Shared.Chat;
using Content.Shared.CombatMode;
using Content.Shared.Emag.Systems;
using Content.Shared.Toggleable;

namespace Content.Server._Fish.Silicons.Bots;

public sealed partial class FishBeepskySystem : EntitySystem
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
        if (!TryEmag(ent, args.Type))
            return;

        args.Handled = true;
    }

    public bool TryEmag(Entity<FishBeepskyComponent> ent, EmagType type)
    {
        if (!CanEmag(ent, type))
            return false;

        DoEmag(ent);
        return true;
    }

    private bool CanEmag(Entity<FishBeepskyComponent> ent, EmagType type)
    {
        return _emag.CompareFlag(type, EmagType.Interaction) &&
               !_emag.CheckFlag(ent, EmagType.Interaction);
    }

    private void DoEmag(Entity<FishBeepskyComponent> ent)
    {
        _chat.TrySendInGameICMessage(
            ent,
            Loc.GetString("fish-beepsky-secret-phrase"),
            InGameICChatType.Speak,
            hideChat: false);
    }

    private void OnCombatModeChanged(Entity<FishBeepskyComponent> ent, ref CombatModeChangedEvent args)
    {
        _appearance.SetData(ent.Owner, ToggleableVisuals.Enabled, args.IsInCombatMode);
    }
}
