using Content.Server._Sunrise.TTS;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.VoiceMask;

#pragma warning disable IDE0130 // Необходимо сохранить исходное пространство имён частичного типа.
namespace Content.Server.VoiceMask;

public partial class VoiceMaskSystem
{
    /*
     * Хелперы Fish для согласованной работы TTS с врождённой и активной надетой маской голоса.
     */
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityQuery<SubdermalImplantComponent> _subdermalImplantQuery = default!;
    [Dependency] private EntityQuery<VoiceMaskComponent> _voiceMaskQuery = default!;
    [Dependency] private EntityQuery<VoiceMaskerComponent> _voiceMaskerQuery = default!;

    /// <summary>
    /// Применяет TTS-голос от врождённой или активной надетой маски голоса.
    /// </summary>
    private void ApplyVoiceMaskTtsFish(EntityUid uid, TransformSpeakerVoiceEvent args)
    {
        if (_voiceMaskQuery.TryComp(uid, out var innateMask) && innateMask.IsInnate && innateMask.Active)
            args.VoiceId = innateMask.VoiceId;

        if (TryGetActiveWornVoiceMaskVoiceIdFish(uid, out var wornVoiceId))
            args.VoiceId = wornVoiceId;
    }

    /// <summary>
    /// Обновляет голос компонента надетой маски, не затрагивая его при изменении врождённого голоса, импланта или маски вне слотов одежды.
    /// </summary>
    private void TryUpdateWornVoiceMaskerFish(EntityUid maskUid, VoiceMaskComponent component, EntityUid actor, string voiceId)
    {
        if (component.IsInnate || _subdermalImplantQuery.HasComp(maskUid))
            return;

        if (!_voiceMaskerQuery.TryComp(actor, out var maskerComponent))
            return;

        if (_inventory.TryGetContainerSlotEnumerator(actor, out var enumerator, SlotFlags.WITHOUT_POCKET))
        {
            var isWorn = false;
            while (enumerator.NextItem(out var item))
            {
                if (item == maskUid)
                {
                    isWorn = true;
                    break;
                }
            }

            if (!isWorn)
                return;
        }

        maskerComponent.VoiceId = voiceId;
    }

    /// <summary>
    /// Возвращает голос активной надетой маски (исключая карманы), чтобы выключенная или лежащая в кармане маска не перекрывала врождённый голос.
    /// </summary>
    private bool TryGetActiveWornVoiceMaskVoiceIdFish(EntityUid uid, out string voiceId)
    {
        voiceId = string.Empty;
        if (!_voiceMaskerQuery.TryComp(uid, out var maskerComponent))
            return false;

        if (!_inventory.TryGetContainerSlotEnumerator(uid, out var enumerator, SlotFlags.WITHOUT_POCKET))
        {
            voiceId = maskerComponent.VoiceId;
            return true;
        }

        var hasWornMask = false;
        while (enumerator.NextItem(out var item))
        {
            if (!_voiceMaskQuery.TryComp(item, out var wornMask))
                continue;

            hasWornMask = true;
            if (wornMask.Active)
            {
                voiceId = wornMask.VoiceId;
                return true;
            }
        }

        if (hasWornMask)
            return false;

        voiceId = maskerComponent.VoiceId;
        return true;
    }
}
