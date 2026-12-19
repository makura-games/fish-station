using Content.Server.Silicons.Borgs;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Fish.Silicons;

/// <summary>
/// Переносит выбранный TTS-голос между мозгом, MMI и корпусом борга.
/// </summary>
public sealed partial class SiliconBrainVoiceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SiliconVoiceSystem _voice = default!;

    private static readonly ProtoId<TTSVoicePrototype> DefaultVoice = "Portal2FactCore";

    public override void Initialize()
    {
        base.Initialize();

        // Широкие подписки обязательны: EventBus допускает только одну направленную
        // подписку на пару компонента и события, а MMIComponent и BorgChassisComponent
        // уже заняты SharedBorgSystem.
        SubscribeLocalEvent<EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<EntRemovedFromContainerMessage>(OnRemoved);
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

        if (TryComp<BorgChassisComponent>(args.Container.Owner, out var chassis) &&
            args.Container == chassis.BrainContainer)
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

        if (TryComp<BorgChassisComponent>(args.Container.Owner, out var chassis) &&
            args.Container == chassis.BrainContainer)
        {
            CopyVoice(args.Container.Owner, args.Entity);
        }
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
        // Выбранный голос лежит в BorgVoice, если компонент есть.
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
        if (TryComp<BorgVoiceComponent>(uid, out var voice))
        {
            voice.SelectedVoiceId = voiceId;
            Dirty(uid, voice);
        }

        if (TryComp<TTSComponent>(uid, out var tts))
        {
            tts.VoicePrototypeId = voiceId;
            Dirty(uid, tts);
        }

        // Окно могло остаться в OpenInterfaces и открыться снова после возврата управления.
        _voice.RefreshOpenVoiceUi(uid, voiceId);
    }
}
