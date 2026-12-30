using Content.Server._Sunrise.TTS;
using Content.Server.Silicons.Borgs;
using Content.Shared._Fish.Silicons.Components;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Actions;
using Content.Shared.PAI;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Sunrise.Interfaces.Shared;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Fish.Silicons;

/// <summary>
/// Выдаёт мозгам, MMI и ПИИ выбор TTS-голоса и переносит выбранный голос при установке и извлечении.
/// </summary>
public sealed partial class SiliconBrainVoiceSystem : EntitySystem
{
    [Dependency] private ActionContainerSystem _actionContainer = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly EntProtoId VoiceAction = "ActionChangeBorgVoice";
    private static readonly ProtoId<TTSVoicePrototype> DefaultVoice = "Portal2FactCore";

    private ISharedSponsorsManager? _sponsors;

    public override void Initialize()
    {
        base.Initialize();

        IoCManager.Instance!.TryResolveType(out _sponsors);

        // Компоненты выбора голоса добавляются на MapInit, а не на ComponentStartup:
        // иначе неинициализированный спавн получает лишние компоненты и падает UninitializedSaveTest.
        SubscribeLocalEvent<BorgBrainComponent, MapInitEvent>(OnBrainMapInit);
        SubscribeLocalEvent<PAIComponent, MapInitEvent>(OnPaiMapInit);
        SubscribeLocalEvent<FishSiliconVoiceComponent, MapInitEvent>(OnVoiceMapInit);

        // Направленные подписки на MMI и шасси борга уже заняты SharedBorgSystem.
        SubscribeLocalEvent<EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<EntRemovedFromContainerMessage>(OnRemoved);

        SubscribeLocalEvent<BoundUserInterfaceMessageAttempt>(OnVoiceUiAttempt);
        SubscribeLocalEvent<FishSiliconVoiceComponent, SiliconVoiceChangeActionEvent>(OnVoiceAction,
            after: [typeof(SiliconVoiceSystem)]);
        SubscribeLocalEvent<FishSiliconVoiceComponent, BorgVoiceChangeMessage>(OnVoiceChanged,
            after: [typeof(SiliconVoiceSystem)]);
        SubscribeLocalEvent<FishSiliconVoiceComponent, TransformSpeakerVoiceEvent>(OnTransformSpeakerVoice,
            after: [typeof(SiliconVoiceSystem)]);
    }

    private void OnBrainMapInit(Entity<BorgBrainComponent> ent, ref MapInitEvent args)
    {
        EnsureVoiceSelection(ent.Owner);
    }

    private void OnPaiMapInit(Entity<PAIComponent> ent, ref MapInitEvent args)
    {
        EnsureVoiceSelection(ent.Owner);
    }

    private void OnVoiceMapInit(Entity<FishSiliconVoiceComponent> ent, ref MapInitEvent args)
    {
        EnsureVoiceSelection(ent.Owner);
    }

    private void OnInserted(EntInsertedIntoContainerMessage args)
    {
        if (_timing.ApplyingState)
            return;

        if (TryComp<MMIComponent>(args.Container.Owner, out var mmi) && args.Container.ID == mmi.BrainSlotId)
        {
            CopyVoice(args.Entity, args.Container.Owner);
            return;
        }

        if (TryComp<BorgChassisComponent>(args.Container.Owner, out var borgChassis) &&
            args.Container == borgChassis.BrainContainer)
        {
            CopyVoice(args.Entity, args.Container.Owner);
        }
    }

    private void OnRemoved(EntRemovedFromContainerMessage args)
    {
        if (_timing.ApplyingState)
            return;

        if (TryComp<MMIComponent>(args.Container.Owner, out var mmi) && args.Container.ID == mmi.BrainSlotId)
        {
            CopyVoice(args.Container.Owner, args.Entity);
            SetVoice(args.Container.Owner, DefaultVoice);
            return;
        }

        if (TryComp<BorgChassisComponent>(args.Container.Owner, out var borgChassis) &&
            args.Container == borgChassis.BrainContainer)
        {
            CopyVoice(args.Container.Owner, args.Entity);
        }
    }

    private void OnVoiceUiAttempt(BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is not BorgVoiceUiKey || args.Message is not BorgVoiceChangeMessage msg)
            return;

        if (!TryComp<BorgVoiceComponent>(args.Target, out var borgVoice))
            return;

        if (!_player.TryGetSessionByEntity(args.Actor, out var session))
        {
            args.Cancel();
            return;
        }

        // Менять голос может только сущность, которой сейчас управляет этот игрок.
        if (args.Actor != args.Target)
        {
            args.Cancel();
            return;
        }

        if (!CanChangeVoice((args.Target, borgVoice), msg.VoiceId, session))
            args.Cancel();
    }

    private void OnVoiceAction(Entity<FishSiliconVoiceComponent> ent, ref SiliconVoiceChangeActionEvent args)
    {
        if (args.Performer == ent.Owner)
            return;

        TryCloseVoiceUi(ent.Owner);
        args.Handled = false;
    }

    private void OnVoiceChanged(Entity<FishSiliconVoiceComponent> ent, ref BorgVoiceChangeMessage args)
    {
        if (!BorgVoiceUiKey.Key.Equals(args.UiKey))
            return;

        if (!_player.TryGetSessionByEntity(args.Actor, out var session))
            return;

        // Попапы уже показал OnVoiceUiAttempt; повторно их не дублируем.
        TryChangeVoice(ent.Owner, args.VoiceId, session, quiet: true);
    }

    private void OnTransformSpeakerVoice(Entity<FishSiliconVoiceComponent> ent, ref TransformSpeakerVoiceEvent args)
    {
        if (!TryComp<BorgVoiceComponent>(ent, out var borgVoice))
            return;

        // Пустой эффект не должен подменять обычное звучание мозга и ПИИ.
        if (string.IsNullOrWhiteSpace(borgVoice.VoiceEffect))
            args.Effect = null;
    }

    /// <summary>
    /// Добавляет мозгу, MMI или ПИИ компоненты и действие выбора голоса, если их ещё нет.
    /// </summary>
    public void EnsureVoiceSelection(EntityUid uid)
    {
        EnsureComp<FishSiliconVoiceComponent>(uid);

        var addedVoice = false;
        if (!TryComp<BorgVoiceComponent>(uid, out var borgVoice))
        {
            borgVoice = AddComp<BorgVoiceComponent>(uid);
            addedVoice = true;
        }

        if (addedVoice || borgVoice.SelectedVoiceId == null)
        {
            borgVoice.SelectedVoiceId = DefaultVoice;
            Dirty(uid, borgVoice);
        }

        if (addedVoice)
        {
            borgVoice.VoiceEffect = string.Empty;
            Dirty(uid, borgVoice);
        }

        if (!HasComp<TTSComponent>(uid))
        {
            var tts = AddComp<TTSComponent>(uid);
            tts.VoicePrototypeId = borgVoice.SelectedVoiceId ?? DefaultVoice;
            Dirty(uid, tts);
        }
        else if (borgVoice.SelectedVoiceId is { } selected)
        {
            SyncSpeechVoice(uid, selected);
        }

        _ui.SetUi(uid, BorgVoiceUiKey.Key, new InterfaceData("BorgVoiceBoundUserInterface"));

        if (_actionContainer.HasAction(uid, VoiceAction))
            return;

        EntityUid? actionEnt = null;
        _actions.AddAction(uid, ref actionEnt, VoiceAction);

        if (TryComp<FishSiliconVoiceComponent>(uid, out var fishSiliconVoice))
            fishSiliconVoice.Action = actionEnt;
    }

    /// <summary>
    /// Проверяет, может ли сессия сменить TTS-голос сущности. Состояние не меняет.
    /// </summary>
    public bool CanChangeVoice(Entity<BorgVoiceComponent?> ent, string voiceId, ICommonSession session, bool quiet = false)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        // Менять голос может только сущность, которой сейчас управляет этот игрок.
        if (session.AttachedEntity != ent.Owner)
            return false;

        if (CanSelectVoice(ent.Comp, voiceId, session))
            return true;

        if (quiet)
            return false;

        if (!_proto.TryIndex<TTSVoicePrototype>(voiceId, out var rejected))
        {
            _popup.PopupEntity(Loc.GetString("borg-voice-popup-invalid"), ent.Owner, ent.Owner, PopupType.MediumCaution);
            return false;
        }

        if (rejected.SponsorOnly)
        {
            _popup.PopupEntity(Loc.GetString("borg-voice-popup-sponsor-only"), ent.Owner, ent.Owner, PopupType.MediumCaution);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("borg-voice-popup-invalid"), ent.Owner, ent.Owner, PopupType.MediumCaution);
        return false;
    }

    /// <summary>
    /// Пытается сменить TTS-голос сущности после проверки <see cref="CanChangeVoice"/>.
    /// </summary>
    public bool TryChangeVoice(Entity<BorgVoiceComponent?> ent, string voiceId, ICommonSession session, bool quiet = false)
    {
        if (!CanChangeVoice(ent, voiceId, session, quiet))
            return false;

        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        SetVoice(ent.Owner, voiceId);
        SyncSpeechVoice(ent.Owner, voiceId);
        RefreshOpenVoiceUi(ent.Owner, voiceId);
        return true;
    }

    /// <summary>
    /// Закрывает окно выбора голоса, если действие вызвал не владелец сущности.
    /// </summary>
    public bool TryCloseVoiceUi(EntityUid uid)
    {
        _ui.CloseUi(uid, BorgVoiceUiKey.Key);
        return true;
    }

    private bool CanSelectVoice(BorgVoiceComponent borgVoice, string voiceId, ICommonSession session)
    {
        if (!_proto.TryIndex<TTSVoicePrototype>(voiceId, out var voice))
            return false;

        // В выборе участвуют только голоса раунда; текущий нераундовый голос можно оставить.
        if (!voice.RoundStart && borgVoice.SelectedVoiceId != voiceId)
            return false;

        if (voice.SponsorOnly)
        {
            if (_sponsors == null)
                return false;
            if (!_sponsors.TryGetPrototypes(session.UserId, out var allowed) || !allowed.Contains(voiceId))
                return false;
        }

        if (borgVoice.VoiceWhitelist != null && borgVoice.VoiceWhitelist.Count > 0)
            return borgVoice.VoiceWhitelist.Contains(voiceId);

        if (borgVoice.VoiceBlacklist != null && borgVoice.VoiceBlacklist.Count > 0)
            return !borgVoice.VoiceBlacklist.Contains(voiceId);

        return true;
    }

    private void CopyVoice(EntityUid from, EntityUid to)
    {
        if (!TryGetVoice(from, out var voiceId))
        {
            if (HasComp<BorgVoiceComponent>(to) || HasComp<TTSComponent>(to))
                SetVoice(to, DefaultVoice);
            return;
        }

        SetVoice(to, voiceId);
    }

    private bool TryGetVoice(EntityUid uid, out ProtoId<TTSVoicePrototype> voiceId)
    {
        if (TryComp<BorgVoiceComponent>(uid, out var borgVoice) && borgVoice.SelectedVoiceId is { } selected)
        {
            voiceId = selected;
            return true;
        }

        // Человеческий мозг наследует TTS от BaseItem и не имеет BorgVoice.
        if (TryComp<TTSComponent>(uid, out var tts) && tts.VoicePrototypeId is { } speechVoice)
        {
            voiceId = speechVoice;
            return true;
        }

        voiceId = default;
        return false;
    }

    private void SetVoice(EntityUid uid, ProtoId<TTSVoicePrototype> voiceId)
    {
        if (TryComp<BorgVoiceComponent>(uid, out var borgVoice))
        {
            borgVoice.SelectedVoiceId = voiceId;
            Dirty(uid, borgVoice);
        }

        SyncSpeechVoice(uid, voiceId);
        RefreshOpenVoiceUi(uid, voiceId);
    }

    private void SyncSpeechVoice(EntityUid uid, ProtoId<TTSVoicePrototype> voiceId)
    {
        if (!TryComp<TTSComponent>(uid, out var tts))
            return;

        tts.VoicePrototypeId = voiceId;
        Dirty(uid, tts);
    }

    private void RefreshOpenVoiceUi(EntityUid uid, ProtoId<TTSVoicePrototype> voiceId)
    {
        if (!_ui.TryGetUiState<BorgVoiceChangeState>(uid, BorgVoiceUiKey.Key, out var state))
            return;

        if (state.CurrentVoiceId == voiceId.Id)
            return;

        _ui.SetUiState(uid, BorgVoiceUiKey.Key, new BorgVoiceChangeState(voiceId.Id, state.AvailableVoices));
    }
}
