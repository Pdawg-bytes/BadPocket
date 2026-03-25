using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Common;

static class AudioDecoder
{
    public static void Decode(string inputFile, string outputFile)
    {
        if (!File.Exists(inputFile))
        {
            Console.WriteLine($"Error: File not found: {inputFile}");
            return;
        }

        using BinaryReader br = new(File.OpenRead(inputFile));

        var magic = br.ReadBytes(4);
        if (magic[0] != 'P' || magic[1] != 'K' || magic[2] != 'M' || magic[3] != 'F')
        {
            Console.WriteLine("Error: Invalid PKMF file format.");
            return;
        }

        if (File.Exists(outputFile))
        {
            Console.WriteLine($"Warning: Output file already exists and will be overwritten: {outputFile}");
            File.Delete(outputFile);
        }

        ushort ticksPerBeat = br.ReadUInt16();
        uint tempoUs        = br.ReadUInt32();
        byte minNote        = br.ReadByte();
        byte maxNote        = br.ReadByte();

        double bpm = Math.Round(60_000_000.0 / tempoUs, 2);

        Console.WriteLine($"Decoding audio:");
        Console.WriteLine($"  BPM:            {bpm}, Tempo: {tempoUs}us/beat");
        Console.WriteLine($"  Ticks per beat: {ticksPerBeat}");
        Console.WriteLine($"  Note range:     {minNote}-{maxNote}");

        var midiFile = new MidiFile
        {
            TimeDivision = new TicksPerQuarterNoteTimeDivision((short)ticksPerBeat)
        };

        TrackChunk tempoTrack = new();
        tempoTrack.Events.Add(new SetTempoEvent(tempoUs));
        midiFile.Chunks.Add(tempoTrack);

        TrackChunk track = new();
        long currentTime = 0;
        int eventCount   = 0;

        try
        {
            while (br.BaseStream.Position < br.BaseStream.Length)
            {
                long delta = ReadCompactDelta(br);
                currentTime += delta;

                byte eventCountInGroup = br.ReadByte();

                for (int i = 0; i < eventCountInGroup; i++)
                {
                    byte eventByte = br.ReadByte();
                    long deltaTime = (i == 0) ? delta : 0;

                    if (eventByte == 0x00)
                    {
                        // Percussion
                        track.Events.Add(new NoteOnEvent(new SevenBitNumber(36), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(9),
                            DeltaTime = deltaTime
                        });
                        eventCount++;
                    }
                    else if (eventByte == 0xC2)
                    {
                        // Octave chord ON
                        byte offset   = br.ReadByte();
                        byte baseNote = (byte)(minNote + offset);

                        track.Events.Add(new NoteOnEvent(new SevenBitNumber(baseNote), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(0),
                            DeltaTime = deltaTime
                        });

                        track.Events.Add(new NoteOnEvent(new SevenBitNumber((byte)(baseNote + 12)), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(0),
                            DeltaTime = 0
                        });

                        eventCount += 2;
                    }
                    else if (eventByte == 0xC3)
                    {
                        // Octave chord OFF
                        byte offset   = br.ReadByte();
                        byte baseNote = (byte)(minNote + offset);

                        track.Events.Add(new NoteOffEvent(new SevenBitNumber(baseNote), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(0),
                            DeltaTime = deltaTime
                        });

                        track.Events.Add(new NoteOffEvent(new SevenBitNumber((byte)(baseNote + 12)), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(0),
                            DeltaTime = 0
                        });

                        eventCount += 2;
                    }
                    else if (eventByte == 0xC0)
                    {
                        // Extended note ON
                        byte offset = br.ReadByte();
                        byte note   = (byte)(minNote + offset);

                        track.Events.Add(new NoteOnEvent(new SevenBitNumber(note), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(0),
                            DeltaTime = deltaTime
                        });

                        eventCount++;
                    }
                    else if (eventByte == 0xC1)
                    {
                        // Extended note OFF
                        byte offset = br.ReadByte();
                        byte note   = (byte)(minNote + offset);

                        track.Events.Add(new NoteOffEvent(new SevenBitNumber(note), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(0),
                            DeltaTime = deltaTime
                        });

                        eventCount++;
                    }
                    else if ((eventByte & 0xC0) == 0x80)
                    {
                        // Short note ON
                        byte offset = (byte)(eventByte & 0x3F);
                        byte note   = (byte)(minNote + offset);

                        track.Events.Add(new NoteOnEvent(new SevenBitNumber(note), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(0),
                            DeltaTime = deltaTime
                        });

                        eventCount++;
                    }
                    else if ((eventByte & 0xC0) == 0x40)
                    {
                        // Short note OFF
                        byte offset = (byte)(eventByte & 0x3F);
                        byte note   = (byte)(minNote + offset);

                        track.Events.Add(new NoteOffEvent(new SevenBitNumber(note), new SevenBitNumber(100))
                        {
                            Channel   = new FourBitNumber(0),
                            DeltaTime = deltaTime
                        });

                        eventCount++;
                    }
                }
            }
        }
        catch (EndOfStreamException) { }

        midiFile.Chunks.Add(track);
        midiFile.Write(outputFile);

        Console.WriteLine($"  Decoded {eventCount} events");
        Console.WriteLine($"Decoding complete. Saved to: {outputFile}");
    }

    static long ReadCompactDelta(BinaryReader br)
    {
        byte first = br.ReadByte();

        if ((first & 0x80) == 0)
        {
            return first;
        }
        else if ((first & 0xF0) == 0xE0)
        {
            byte second = br.ReadByte();
            return ((first & 0x0F) << 8) | second;
        }
        else if ((first & 0xF8) == 0xF0)
        {
            byte second = br.ReadByte();
            byte third  = br.ReadByte();
            return ((first & 0x07) << 16) | (second << 8) | third;
        }
        else
        {
            throw new InvalidDataException($"Invalid delta byte: 0x{first:X2}");
        }
    }
}