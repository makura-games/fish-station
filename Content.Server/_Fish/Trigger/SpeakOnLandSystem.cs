using Content.Server.Chat.Systems;
using Content.Shared._Fish.Trigger;
using Content.Shared.Chat;
using Content.Shared.Throwing;

namespace Content.Server._Fish.Trigger;

/// <summary>
/// Обрабатывает <see cref="SpeakOnLandComponent"/> и произносит фразу сущности при событии <see cref="LandEvent"/>.
/// </summary>
public sealed partial class SpeakOnLandSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpeakOnLandComponent, LandEvent>(OnLand);
    }

    private void OnLand(Entity<SpeakOnLandComponent> ent, ref LandEvent args)
    {
        // Префикс ">" гарантирует, что сообщение будет произнесено вслух, даже если начинается с точки.
        var message = '>' + Loc.GetString(ent.Comp.Text);
        _chat.TrySendInGameICMessage(ent.Owner, message, InGameICChatType.Speak, true);
    }
}
