using Content.Shared._Fish.NPC;
using Content.Shared.Chat;

namespace Content.Server._Fish.NPC;

public sealed partial class FishNpcBrainSystem
{
    private void SpeakAction(EntityUid uid, FishNpcBrainComponent brain, FishNpcMode mode)
    {
        var key = mode switch
        {
            FishNpcMode.FormSquad => "fish-npc-brain-form-squad",
            FishNpcMode.Hunt => "fish-npc-brain-hunt",
            FishNpcMode.TakeCover => "fish-npc-brain-take-cover",
            FishNpcMode.Suppress => "fish-npc-brain-suppress",
            FishNpcMode.BlindSuppress => "fish-npc-brain-blind-suppress",
            FishNpcMode.CqbAdvance => "fish-npc-brain-cqb",
            FishNpcMode.CqcMelee => "fish-npc-brain-cqc",
            FishNpcMode.RetreatRegen => "fish-npc-brain-retreat",
            FishNpcMode.HoldChoke => "fish-npc-brain-hold",
            FishNpcMode.Messenger => "fish-npc-brain-messenger",
            FishNpcMode.Reinforce => "fish-npc-brain-reinforce",
            FishNpcMode.Search => "fish-npc-brain-search",
            FishNpcMode.Flank => "fish-npc-brain-flank",
            FishNpcMode.Reload => "fish-npc-brain-reload",
            FishNpcMode.Peek => "fish-npc-brain-peek",
            FishNpcMode.Assault => "fish-npc-brain-assault",
            FishNpcMode.Medic => "fish-npc-brain-medic",
            FishNpcMode.Regroup => "fish-npc-brain-regroup",
            FishNpcMode.Breach => "fish-npc-brain-breach",
            FishNpcMode.SquadRetreat => "fish-npc-brain-squad-retreat",
            FishNpcMode.Patrol => "fish-npc-brain-patrol",
            FishNpcMode.Recover => "fish-npc-brain-recover",
            FishNpcMode.Drag => "fish-npc-brain-drag",
            _ => "fish-npc-brain-idle",
        };

        Speak(uid, brain, key);
    }

    /// <summary>
    /// Каждое новое действие озвучивается в локальный чат.
    /// </summary>
    private void Speak(EntityUid uid, FishNpcBrainComponent brain, string key)
    {
        var curTime = _timing.CurTime;
        if (brain.LastSpokenKey == key && curTime < brain.NextSpeak)
            return;

        brain.LastSpokenKey = key;
        brain.NextSpeak = curTime + TimeSpan.FromSeconds(brain.SpeakCooldownSeconds);
        var message = Loc.GetString(key);
        _chat.TrySendInGameICMessage(
            uid,
            message,
            InGameICChatType.Speak,
            hideChat: false,
            ignoreActionBlocker: true);
    }
}
