using Content.Server._Sunrise.TTS;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

// Необходимо поскольку этот partial класс расширяет тип другого форка и должен сохранять исходный namespace несмотря на расположение файла в _Fish.
#pragma warning disable IDE0130
namespace Content.Server.Silicons.Borgs;

public sealed partial class SiliconVoiceSystem
{
    /// <summary>
    /// Пытается сменить TTS-голос сущности, которой управляет указанная сессия.
    /// </summary>
    public bool TryChangeVoice(
        EntityUid uid,
        string voiceId,
        ICommonSession session,
        BorgVoiceComponent? component = null,
        bool popup = false)
    {
        if (!Resolve(uid, ref component, false))
            return false;

        // Нельзя сменить голос чужой сущности поддельным запросом.
        if (session.AttachedEntity != uid)
            return false;

        if (!CanUseVoice(uid, component, voiceId, session))
        {
            if (!popup)
                return false;

            if (!ProtoMan.TryIndex<TTSVoicePrototype>(voiceId, out var rejected))
            {
                _popup.PopupEntity(Loc.GetString("borg-voice-popup-invalid"), uid, uid, PopupType.MediumCaution);
                return false;
            }

            if (rejected.SponsorOnly)
            {
                _popup.PopupEntity(Loc.GetString("borg-voice-popup-sponsor-only"), uid, uid, PopupType.MediumCaution);
                return false;
            }

            // Отказ без установки голоса, если он скрыт whitelist, blacklist или roundStart.
            _popup.PopupEntity(Loc.GetString("borg-voice-popup-invalid"), uid, uid, PopupType.MediumCaution);
            return false;
        }

        if (!ProtoMan.TryIndex<TTSVoicePrototype>(voiceId, out var voice))
            return false;

        component.SelectedVoiceId = voiceId;
        Dirty(uid, component);

        // Выбранный голос пишется и в TTS, чтобы речь, радио и шёпот брали одно значение.
        if (TryComp<TTSComponent>(uid, out var tts))
        {
            tts.VoicePrototypeId = voiceId;
            Dirty(uid, tts);
        }

        if (popup)
        {
            _popup.PopupEntity(
                Loc.GetString("borg-voice-popup-changed", ("voice", Loc.GetString(voice.Name))),
                uid,
                uid,
                PopupType.Medium);
        }

        var state = CreateVoiceChangeState(uid, component, session);
        _uiSystem.SetUiState(uid, BorgVoiceUiKey.Key, state);
        return true;
    }

    /// <summary>
    /// Обновляет сохранённый текущий голос окна, если оно уже открывалось.
    /// Сессия при переносе может быть отсоединена, поэтому список доступных голосов берётся из прошлого состояния.
    /// </summary>
    public void RefreshOpenVoiceUi(EntityUid uid, ProtoId<TTSVoicePrototype> voiceId)
    {
        if (!_uiSystem.TryGetUiState<BorgVoiceChangeState>(uid, BorgVoiceUiKey.Key, out var state))
            return;

        if (state.CurrentVoiceId == voiceId.Id)
            return;

        _uiSystem.SetUiState(uid, BorgVoiceUiKey.Key, new BorgVoiceChangeState(voiceId.Id, state.AvailableVoices));
    }
}
