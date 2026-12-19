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
    private static readonly ProtoId<TTSVoicePrototype> DefaultVoice = "Portal2FactCore";

    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Широкие подписки: направленные события MMI и корпуса уже заняты SharedBorgSystem.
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
        if (!TryComp<BorgVoiceComponent>(from, out var source) || source.SelectedVoiceId == null)
        {
            if (TryComp<BorgVoiceComponent>(to, out _))
                SetVoice(to, DefaultVoice);
            return;
        }

        SetVoice(to, source.SelectedVoiceId.Value);
    }

    private void SetVoice(EntityUid uid, ProtoId<TTSVoicePrototype> voiceId)
    {
        if (!TryComp<BorgVoiceComponent>(uid, out var voice))
            return;

        voice.SelectedVoiceId = voiceId;
        Dirty(uid, voice);

        if (!TryComp<TTSComponent>(uid, out var tts))
            return;

        tts.VoicePrototypeId = voiceId;
        Dirty(uid, tts);
    }
}
