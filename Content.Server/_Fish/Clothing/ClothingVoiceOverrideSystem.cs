using Content.Server._Sunrise.TTS;
using Content.Server.VoiceMask;
using Content.Shared._Fish.Clothing;
using Content.Shared.Inventory;

namespace Content.Server._Fish.Clothing;

/// <summary>
/// Applies TTS voice overrides from equipped clothing items.
/// </summary>
public sealed partial class ClothingVoiceOverrideSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityQuery<ClothingVoiceOverrideComponent> _voiceOverrideQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InventoryComponent, TransformSpeakerVoiceEvent>(OnTransformSpeakerVoice, before: [typeof(VoiceMaskSystem)]);
    }

    private void OnTransformSpeakerVoice(Entity<InventoryComponent> ent, ref TransformSpeakerVoiceEvent args)
    {
        var slots = _inventory.GetSlotEnumerator(ent.AsNullable(), SlotFlags.WITHOUT_POCKET);
        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } item || !_voiceOverrideQuery.TryComp(item, out var voiceOverride))
                continue;

            args.VoiceId = voiceOverride.VoiceId;
            break;
        }
    }
}
