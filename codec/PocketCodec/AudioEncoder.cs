using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

internal static class AudioEncoder
{
    record class MusicEvent(long Time, string Type, byte Note);

    public static void Encode(string inputFile, string outputFile, int quantize, int startDelayMs, int? musicChannel, int percChannel)
    {
        if (!File.Exists(inputFile))
        {
            Console.WriteLine($"Error: File not found: {inputFile}");
            return;
        }

        MidiFile midiFile = MidiFile.Read(inputFile);
        TempoMap tempoMap = midiFile.GetTempoMap();

        var timeDivision = midiFile.TimeDivision as TicksPerQuarterNoteTimeDivision;
        if (timeDivision == null)
        {
            Console.WriteLine("Error: Only MIDI files with ticks-per-quarter-note timing are supported.");
            return;
        }

        int ticksPerBeat = timeDivision.TicksPerQuarterNote;
        long tempoUs     = 500000;

        foreach (var timedEvent in midiFile.GetTimedEvents())
        {
            if (timedEvent.Event is SetTempoEvent setTempoEvent)
            {
                tempoUs = setTempoEvent.MicrosecondsPerQuarterNote;
                break;
            }
        }

        double bpm           = Math.Round(60_000_000.0 / tempoUs, 2);
        double ticksPerSec   = (ticksPerBeat * 1_000_000.0) / tempoUs;
        long startDelayTicks = (long)((startDelayMs * ticksPerSec / 1000.0) + 0.5);

        var channelEvents    = new Dictionary<int, List<MusicEvent>>();
        var percussionEvents = new List<MusicEvent>();

        foreach (var timedEvent in midiFile.GetTimedEvents())
        {
            MidiEvent midiEventObj = timedEvent.Event;
            long time              = timedEvent.Time;

            if (midiEventObj is NoteOnEvent noteOn)
            {
                long qt = QuantizeTime(time, quantize) + startDelayTicks;

                if (noteOn.Channel == percChannel)
                {
                    if (noteOn.Velocity > 0)
                        percussionEvents.Add(new MusicEvent(qt, "perc", 0));
                }
                else
                {
                    if (!channelEvents.ContainsKey(noteOn.Channel))
                        channelEvents[noteOn.Channel] = [];

                    channelEvents[noteOn.Channel].Add(new MusicEvent(qt, noteOn.Velocity > 0 ? "on" : "off", (byte)noteOn.NoteNumber));
                }
            }
            else if (midiEventObj is NoteOffEvent noteOff)
            {
                long qt = QuantizeTime(time, quantize) + startDelayTicks;

                if (noteOff.Channel != percChannel)
                {
                    if (!channelEvents.ContainsKey(noteOff.Channel))
                        channelEvents[noteOff.Channel] = [];

                    channelEvents[noteOff.Channel].Add(new MusicEvent(qt, "off", (byte)noteOff.NoteNumber));
                }
            }
        }

        int detectedMusicChannel     = musicChannel ?? DetectMusicChannel(channelEvents);
        List<MusicEvent> musicEvents = channelEvents.TryGetValue(detectedMusicChannel, out List<MusicEvent>? value)
            ? value : [];

        List<MusicEvent> allEvents = musicEvents.Concat(percussionEvents).OrderBy(e => e.Time).ToList();

        byte minNote  = musicEvents.Count > 0 ? musicEvents.Min(e => e.Note) : (byte)0;
        byte maxNote  = musicEvents.Count > 0 ? musicEvents.Max(e => e.Note) : (byte)127;
        int noteRange = maxNote - minNote + 1;

        var groupedEvents = GroupSimultaneousEvents(allEvents, minNote);

        using BinaryWriter bw = new(File.Create(outputFile));

        bw.Write("PKMF"u8.ToArray());
        bw.Write((ushort)ticksPerBeat);
        bw.Write((uint)tempoUs);
        bw.Write(minNote);
        bw.Write(maxNote);

        long lastTime = 0;
        foreach (var group in groupedEvents)
        {
            long currentTime = group[0].Time;
            long delta       = currentTime - lastTime;
            lastTime         = currentTime;

            WriteCompactDelta(bw, delta);
            bw.Write((byte)group.Count);

            foreach (var evt in group)
                WriteEvent(bw, evt, minNote);
        }

        long originalSize   = new FileInfo(inputFile).Length;
        long compressedSize = new FileInfo(outputFile).Length;
        double ratio        = (1 - (double)compressedSize / originalSize) * 100;

        Console.WriteLine($"Audio encoding complete");
        Console.WriteLine($"Compression ratio: {ratio:F1}%");
        Console.WriteLine($"BPM:               {bpm}");
        Console.WriteLine($"Music events:      {musicEvents.Count}");
        Console.WriteLine($"Percussion events: {percussionEvents.Count}");
        Console.WriteLine($"Event groups:      {groupedEvents.Count}");
        Console.WriteLine($"Note range:        {minNote}-{maxNote} (span: {noteRange})");
        Console.WriteLine($"Ticks per beat:    {ticksPerBeat}");
        Console.WriteLine($"Quantization:      {quantize} ticks");
        if (startDelayTicks > 0)
            Console.WriteLine($"Start delay:       {startDelayMs} ms ({startDelayTicks} ticks)");
    }


    static long QuantizeTime(long time, int quantum)
    {
        if (quantum <= 1) return time;
        return (time / quantum) * quantum;
    }

    static int DetectMusicChannel(Dictionary<int, List<MusicEvent>> channelEvents)
    {
        if (channelEvents.Count == 0) return 0;

        return channelEvents
            .OrderByDescending(kvp => kvp.Value.Select(e => e.Note).Distinct().Count())
            .First()
            .Key;
    }


    static List<List<MusicEvent>> GroupSimultaneousEvents(List<MusicEvent> allEvents, byte minNote)
    {
        List<List<MusicEvent>> grouped = [];
        int i = 0;

        while (i < allEvents.Count)
        {
            long currentTime       = allEvents[i].Time;
            List<MusicEvent> group = [ allEvents[i] ];

            int j = i + 1;
            while (j < allEvents.Count && allEvents[j].Time == currentTime)
            {
                group.Add(allEvents[j]);
                j++;
            }

            List<MusicEvent> compressedGroup = CompressOctavePairs(group);
            grouped.Add(compressedGroup);
            i = j;
        }

        return grouped;
    }

    static List<MusicEvent> CompressOctavePairs(List<MusicEvent> group)
    {
        List<MusicEvent> compressed = [];
        HashSet<int> used           = [];

        for (int i = 0; i < group.Count; i++)
        {
            if (used.Contains(i) || group[i].Type == "perc")
            {
                if (!used.Contains(i))
                    compressed.Add(group[i]);
                continue;
            }

            bool foundOctave = false;
            if (group[i].Type is "on" or "off")
            {
                for (int j = i + 1; j < group.Count; j++)
                {
                    if (used.Contains(j) || group[j].Type != group[i].Type)
                        continue;

                    if (Math.Abs(group[j].Note - group[i].Note) == 12)
                    {
                        byte baseNote = Math.Min(group[i].Note, group[j].Note);
                        compressed.Add(new MusicEvent(group[i].Time, $"octave_{group[i].Type}", baseNote));
                        used.Add(i);
                        used.Add(j);
                        foundOctave = true;
                        break;
                    }
                }
            }

            if (!foundOctave)
            {
                compressed.Add(group[i]);
                used.Add(i);
            }
        }

        return compressed;
    }


    static void WriteCompactDelta(BinaryWriter bw, long value)
    {
        if (value < 128)
        {
            bw.Write((byte)value);
        }
        else if (value < 4096)
        {
            int highBits = (int)(value >> 8) & 0x0F;
            int lowByte  = (int)value & 0xFF;
            bw.Write((byte)(0xE0 | highBits));
            bw.Write((byte)lowByte);
        }
        else
        {
            int highBits = (int)(value >> 16) & 0x07;
            int midByte  = (int)(value >> 8) & 0xFF;
            int lowByte  = (int)value & 0xFF;
            bw.Write((byte)(0xF0 | highBits));
            bw.Write((byte)midByte);
            bw.Write((byte)lowByte);
        }
    }

    static void WriteEvent(BinaryWriter bw, MusicEvent evt, byte minNote)
    {
        switch (evt.Type)
        {
            case "perc":
                bw.Write((byte)0x00);
                break;
            case "octave_on":
                {
                    byte noteOffset = (byte)(evt.Note - minNote);
                    bw.Write((byte)0xC2);
                    bw.Write(noteOffset);
                    break;
                }
            case "octave_off":
                {
                    byte noteOffset = (byte)(evt.Note - minNote);
                    bw.Write((byte)0xC3);
                    bw.Write(noteOffset);
                    break;
                }
            case "on":
                {
                    byte noteOffset = (byte)(evt.Note - minNote);
                    if (noteOffset > 127) noteOffset = 127;
                    if (noteOffset <= 63)
                    {
                        bw.Write((byte)(0x80 | noteOffset));
                    }
                    else
                    {
                        bw.Write((byte)0xC0);
                        bw.Write(noteOffset);
                    }
                    break;
                }
            case "off":
                {
                    byte noteOffset = (byte)(evt.Note - minNote);
                    if (noteOffset > 127) noteOffset = 127;
                    if (noteOffset <= 63)
                    {
                        bw.Write((byte)(0x40 | noteOffset));
                    }
                    else
                    {
                        bw.Write((byte)0xC1);
                        bw.Write(noteOffset);
                    }
                    break;
                }
        }
    }
}