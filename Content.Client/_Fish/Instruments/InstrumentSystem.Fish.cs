using Robust.Shared.Audio.Midi;

// ReSharper disable once CheckNamespace
namespace Content.Client.Instruments;

/// <summary>
/// Fish: предотвращает создание нового FluidSynth-рендерера (и синхронную загрузку SoundFont)
/// при получении служебных MIDI-событий (SystemReset / AllNotesOff) или для неиграющего инструмента.
/// </summary>
public sealed partial class InstrumentSystem
{
    /// <summary>
    /// Возвращает true только если инструмент активен и в пакете есть воспроизводимые (не служебные) MIDI-события.
    /// </summary>
    internal static bool CanFishSetupRendererFromMidiEvent(
        InstrumentComponent instrument,
        RobustMidiEvent[]? midiEvents)
    {
        return CanFishSetupRendererFromMidiEvent(instrument.Playing, instrument.SequenceStartTick, midiEvents);
    }

    internal static bool CanFishSetupRendererFromMidiEvent(
        bool playing,
        uint sequenceStartTick,
        RobustMidiEvent[]? midiEvents)
    {
        if (!playing || sequenceStartTick != 0)
            return false;

        if (midiEvents == null || midiEvents.Length == 0)
            return false;

        foreach (var ev in midiEvents)
        {
            if (ev.MidiCommand != RobustMidiCommand.SystemMessage)
                return true;
        }

        return false;
    }
}
