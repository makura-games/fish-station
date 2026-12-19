using System.Linq;
using Content.Server._Sunrise.TTS;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Popups;
using Content.Sunrise.Interfaces.Shared;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Silicons.Borgs;

/// <summary>
/// System that handles cyborg voice changing functionality.
/// </summary>
public sealed partial class SiliconVoiceSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    [Dependency] private IPlayerManager _playerManager = default!;

    private ISharedSponsorsManager? _sponsorsManager;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgVoiceComponent, MapInitEvent>(OnBorgVoiceStartup);

        SubscribeLocalEvent<BorgVoiceComponent, SiliconVoiceChangeActionEvent>(OnBorgVoiceChangeAction);

        // Subscribe to TTS voice transformation
        SubscribeLocalEvent<BorgVoiceComponent, TransformSpeakerVoiceEvent>(OnTransformSpeakerVoice);

        // Initialize sponsors manager
        IoCManager.Instance!.TryResolveType(out _sponsorsManager);

        // Subscribe to UI events
        Subs.BuiEvents<BorgVoiceComponent>(BorgVoiceUiKey.Key, subs =>
        {
            subs.Event<BorgVoiceChangeMessage>(OnBorgVoiceChangeMessage);
        });
    }

    private void OnBorgVoiceChangeAction(EntityUid uid, BorgVoiceComponent component, SiliconVoiceChangeActionEvent args)
    {
        // Open the voice selection UI
        if (!_uiSystem.HasUi(uid, BorgVoiceUiKey.Key))
            return;

        // Fish-start - голос меняет только сущность, которой управляет игрок
        if (args.Performer != uid)
            return;
        // Fish-end

        // Get the player session for the performer
        if (!_playerManager.TryGetSessionByEntity(args.Performer, out var session))
            return;

        var state = CreateVoiceChangeState(uid, component, session);
        _uiSystem.SetUiState(uid, BorgVoiceUiKey.Key, state);
        _uiSystem.OpenUi(uid, BorgVoiceUiKey.Key, session);
    }

    private void OnBorgVoiceChangeMessage(EntityUid uid, BorgVoiceComponent component, BorgVoiceChangeMessage args)
    {
        // Get the player session for the actor
        if (!_playerManager.TryGetSessionByEntity(args.Actor, out var session))
            return;

        // Fish-edit - серверная проверка управления и доступности голоса
        TryChangeVoice(uid, args.VoiceId, session, component, popup: true);
    }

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

        // Fish-start - нельзя сменить голос чужой сущности поддельным запросом
        if (session.AttachedEntity != uid)
            return false;
        // Fish-end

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

            // Fish-edit - отказ без установки голоса, если он скрыт whitelist, blacklist или roundStart
            _popup.PopupEntity(Loc.GetString("borg-voice-popup-invalid"), uid, uid, PopupType.MediumCaution);
            return false;
        }

        if (!ProtoMan.TryIndex<TTSVoicePrototype>(voiceId, out var voice))
            return false;

        component.SelectedVoiceId = voiceId;
        Dirty(uid, component);

        // Fish-start - выбранный голос пишется и в TTS, чтобы речь, радио и шёпот брали одно значение
        if (TryComp<TTSComponent>(uid, out var tts))
        {
            tts.VoicePrototypeId = voiceId;
            Dirty(uid, tts);
        }
        // Fish-end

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

    private void OnBorgVoiceStartup(EntityUid uid, BorgVoiceComponent component, ref MapInitEvent args)
    {
        if (component.SelectedVoiceId != null)
            return;

        var availableVoices = ProtoMan
            .EnumeratePrototypes<TTSVoicePrototype>().Where(v => v.RoundStart && !v.SponsorOnly && CanUseVoice(uid, component, v.ID, null!)).ToList();

        if (availableVoices.Any())
        {
            component.SelectedVoiceId = availableVoices.First().ID;
            Dirty(uid, component);
        }
    }

    private void OnTransformSpeakerVoice(EntityUid uid, BorgVoiceComponent component, TransformSpeakerVoiceEvent args)
    {
        // Use the borg's selected voice instead of the default
        if (component.SelectedVoiceId != null)
        {
            args.VoiceId = component.SelectedVoiceId.Value;
        }

        // Fish-edit - пустой эффект не подменяет обычное звучание мозга и ПИИ
        if (!string.IsNullOrWhiteSpace(component.VoiceEffect))
            args.Effect = component.VoiceEffect;
    }

    private BorgVoiceChangeState CreateVoiceChangeState(EntityUid uid, BorgVoiceComponent component, ICommonSession player)
    {
        var availableVoices = ProtoMan
            .EnumeratePrototypes<TTSVoicePrototype>()
            .Where(v => v.RoundStart && CanUseVoice(uid, component, v.ID, player))
            .Select(v => v.ID)
            .ToList();

        return new BorgVoiceChangeState(component.SelectedVoiceId, availableVoices);
    }

    private bool CanUseVoice(EntityUid uid, BorgVoiceComponent component, string voiceId, ICommonSession player)
    {
        if (!ProtoMan.TryIndex<TTSVoicePrototype>(voiceId, out var voice))
            return false;

        // Fish-start - в выборе участвуют только голоса раунда, текущий нераундовый голос можно оставить
        if (!voice.RoundStart && component.SelectedVoiceId != voiceId)
            return false;
        // Fish-end

        if (voice.SponsorOnly)
        {
            if (_sponsorsManager == null)
                return false;
            if (!_sponsorsManager.TryGetPrototypes(player.UserId, out var allowed) || !allowed.Contains(voiceId))
                return false;
        }

        if (component.VoiceWhitelist != null && component.VoiceWhitelist.Any())
            return component.VoiceWhitelist.Contains(voiceId);

        if (component.VoiceBlacklist != null && component.VoiceBlacklist.Any())
            return !component.VoiceBlacklist.Contains(voiceId);

        return true;
    }
}
