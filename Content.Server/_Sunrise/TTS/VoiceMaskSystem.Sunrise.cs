using Content.Server._Sunrise.TTS;
using Content.Shared._Fish.ObrNadzor; // Fish-edit: оператор надзора сохраняет свой TTS-голос
using Content.Shared._Sunrise.TTS;
using Content.Shared.Implants.Components;
using Content.Shared.Clothing;
using Content.Shared.Inventory; // Fish-edit - доступ к слотам экипировки для проверки надетой маски
using Content.Shared.VoiceMask;
using Content.Shared.Silicons.StationAi;

// ReSharper disable once CheckNamespace
namespace Content.Server.VoiceMask;

public partial class VoiceMaskSystem
{
    [Dependency] private InventorySystem _inventory = default!; // Fish-edit - проверка активности надетой маски голоса

    private void InitializeSunriseVoiceMask()
    {
        SubscribeLocalEvent<TTSComponent, TransformSpeakerVoiceEvent>(OnSpeakerVoiceTransform);
        SubscribeLocalEvent<VoiceMaskComponent, VoiceMaskChangeVoiceMessage>(OnChangeVoice);
        SubscribeLocalEvent<VoiceMaskComponent, ClothingGotUnequippedEvent>(OnSunriseVoiceMaskUnequipped);
    }

    private void OnSunriseVoiceMaskEquipped(EntityUid wearer, VoiceMaskComponent component)
    {
        EnsureComp<VoiceMaskerComponent>(wearer, out var maskerComponent);
        maskerComponent.VoiceId = component.VoiceId;
    }

    private void OnSunriseVoiceMaskUnequipped(Entity<VoiceMaskComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        RemCompDeferred<VoiceMaskerComponent>(args.Wearer);
    }

    private VoiceMaskBuiState CreateSunriseVoiceMaskBuiState(Entity<VoiceMaskComponent> entity)
    {
        return new VoiceMaskBuiState(
            GetCurrentVoiceName(entity),
            entity.Comp.VoiceId,
            entity.Comp.VoiceMaskSpeechVerb,
            entity.Comp.Active,
            entity.Comp.AccentHide,
            entity.Comp.TitleText);
    }

    private void OnSpeakerVoiceTransform(EntityUid uid, TTSComponent component, TransformSpeakerVoiceEvent args)
    {
        // Fish-start - поддержка смены TTS-голоса для врождённой маски и учёт активности надетой маски
        if (TryComp<VoiceMaskComponent>(uid, out var innateMask) && innateMask.IsInnate && innateMask.Active)
            args.VoiceId = innateMask.VoiceId;

        if (TryGetActiveWornVoiceMaskVoiceId(uid, out var wornVoiceId))
            args.VoiceId = wornVoiceId;
        // Fish-end

        // Голосовой имплант находится в отдельном контейнере и не получает TTS-событие через общий implant relay.
        if (!_container.TryGetContainer(uid, ImplanterComponent.ImplantSlotId, out var implantContainer))
            return;

        foreach (var implant in implantContainer.ContainedEntities)
        {
            if (TryComp<VoiceMaskComponent>(implant, out var voiceMask) && voiceMask.Active)
            {
                args.VoiceId = voiceMask.VoiceId;
                break;
            }
        }
    }

    private void OnChangeVoice(EntityUid uid, VoiceMaskComponent component, VoiceMaskChangeVoiceMessage message)
    {
        if (!ProtoMan.TryIndex<TTSVoicePrototype>(message.Voice, out var voiceProto))
            return;

        // Fish-start: оператор надзора сохраняет возможность менять голос маски от своего лица
        // if (HasComp<StationAiHeldComponent>(message.Actor))
        if (HasComp<StationAiHeldComponent>(message.Actor) && !HasComp<ObrNadzorOperatorComponent>(message.Actor))
        // Fish-end
        {
            _popupSystem.PopupEntity(Loc.GetString("voice-mask-ai-cannot-use-this-voice"), uid);
            return;
        }

        component.VoiceId = message.Voice;

        // Fish-start - не перезаписываем голос надетой маски при смене врождённого или имплантированного голоса
        if (!component.IsInnate
            && !HasComp<SubdermalImplantComponent>(uid)
            && TryComp<VoiceMaskerComponent>(message.Actor, out var maskerComponent))
        {
            maskerComponent.VoiceId = message.Voice;
        }
        // Fish-end

        _popupSystem.PopupEntity(Loc.GetString("voice-mask-voice-popup-success"), uid);

        UpdateUI((uid, component));
    }

    // Fish-start - получаем голос активной надетой маски, чтобы выключенная маска не перекрывала врождённый голос
    private bool TryGetActiveWornVoiceMaskVoiceId(EntityUid uid, out string voiceId)
    {
        voiceId = string.Empty;
        if (!TryComp<VoiceMaskerComponent>(uid, out var maskerComponent))
            return false;

        if (!_inventory.TryGetContainerSlotEnumerator(uid, out var enumerator))
        {
            voiceId = maskerComponent.VoiceId;
            return true;
        }

        var hasWornMask = false;
        while (enumerator.NextItem(out var item))
        {
            if (!TryComp<VoiceMaskComponent>(item, out var wornMask))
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
    // Fish-end
}
