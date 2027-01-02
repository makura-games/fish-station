using Content.Server.Chat.Systems;
using Content.Shared._Fish.Silicons.Bots;
using Content.Shared._Fish.Silicons.Bots.Components;
using Content.Shared.Chat;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server._Fish.Silicons.Bots;

public sealed partial class FishBeepskySystem : SharedFishBeepskySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishBeepskyComponent, CombatModeChangedEvent>(OnCombatModeChanged);
        SubscribeLocalEvent<FishBeepskyComponent, MeleeHitEvent>(OnMeleeHit);
    }

    protected override void OnEmagged(Entity<FishBeepskyComponent> ent, ref GotEmaggedEvent args)
    {
        base.OnEmagged(ent, ref args);

        if (!args.Handled)
            return;

        _chat.TrySendInGameICMessage(
            ent,
            Loc.GetString("fish-beepsky-secret-phrase"),
            InGameICChatType.Speak,
            hideChat: false);
    }

    // Fish-edit: цели без выносливости не оглушаются, поэтому получают ушибы дубинкой.
    private void OnMeleeHit(Entity<FishBeepskyComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0 || ent.Comp.AlternativeDamage <= 0f)
            return;

        var damage = new DamageSpecifier
        {
            DamageDict = { ["Blunt"] = ent.Comp.AlternativeDamage }
        };

        foreach (var target in args.HitEntities)
        {
            if (HasComp<StaminaComponent>(target))
                continue;

            _damageable.TryChangeDamage(target, damage, origin: args.User);
        }
    }

    private void OnCombatModeChanged(Entity<FishBeepskyComponent> ent, ref CombatModeChangedEvent args)
    {
        _appearance.SetData(ent.Owner, ToggleableVisuals.Enabled, args.IsInCombatMode);
    }
}
