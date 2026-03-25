#include "synth.h"

#define SCALE_PHASE_INC(ref) (((u16)(ref) * 8000 + PKMF_SAMPLE_RATE/2) / PKMF_SAMPLE_RATE)

static const u16 phaseIncBase[12] = 
{
    SCALE_PHASE_INC(67),
    SCALE_PHASE_INC(71),
    SCALE_PHASE_INC(75),
    SCALE_PHASE_INC(80),
    SCALE_PHASE_INC(84),
    SCALE_PHASE_INC(89),
    SCALE_PHASE_INC(95),
    SCALE_PHASE_INC(100),
    SCALE_PHASE_INC(106),
    SCALE_PHASE_INC(113),
    SCALE_PHASE_INC(119),
    SCALE_PHASE_INC(126)
};

static u16 noteLUT[PKMF_MAX_NOTES];

static s16 lp = 0;

#undef SCALE_PHASE_INC


typedef struct 
{
    u16 phase;
    u16 phaseInc;
    s16 blep;
    u8  note;
    u8  active;
} Voice;

static struct 
{
    u8  minNote;

    u32 tickRate;
    u32 tempoMicroSec;
    u32 tickAccumulator;
    u32 deltaRemaining;

    Voice voices[PKMF_MAX_VOICES];

    u16 lfsr;
    u16 percDelay;

    u8  playing;

    FileReader reader;
} S;


static u16 NoteToPhaseInc(u8 note)
{
    u8 octave = 0;
    u8 semi   = note;

    while (semi >= 12) { semi -= 12; octave++; }
    return phaseIncBase[semi] << octave;
}


static u8 ReadByte()
{
    return FileReader_ReadU8(&S.reader);
}

static u32 ReadDelta()
{
    u8 first = ReadByte();

    if ((first & 0x80) == 0) 
        return first;

    if ((first & 0xF0) == 0xE0) 
    {
        u8 lo = ReadByte();
        return ((u32)(first & 0x0F) << 8) | lo;
    }

    if ((first & 0xF8) == 0xF0) 
    {
        u8 hi = ReadByte();
        u8 lo = ReadByte();
        return ((u32)(first & 0x07) << 16) | ((u32)hi << 8) | lo;
    }

    return 0;
}


static void VoiceOn(u8 note)
{
    for (u32 i = 0; i < PKMF_MAX_VOICES; i++) 
    {
        if (!S.voices[i].active) 
        {
            S.voices[i].phase    = 0;
            S.voices[i].phaseInc = noteLUT[note];
            S.voices[i].note     = note;
            S.voices[i].active   = 1;
            return;
        }
    }

    S.voices[0].phase    = 0;
    S.voices[0].phaseInc = noteLUT[note];
    S.voices[0].note     = note;
    S.voices[0].active   = 1;
}

static void VoiceOff(u8 note)
{
    for (u32 i = 0; i < PKMF_MAX_VOICES; i++) 
    {
        if (S.voices[i].active && S.voices[i].note == note) 
        {
            S.voices[i].active = 0;
            return;
        }
    }
}


static void ProcessEvents()
{
    u8 count = ReadByte();

    for (u8 i = 0; i < count; i++) 
    {
        u8 eventType = ReadByte();

        if (eventType == 0x00) 
        {
            S.percDelay = PKMF_PERC_DECAY;
        } 
        else if (eventType == 0xC0) 
        {
            VoiceOn(S.minNote + ReadByte());
        } 
        else if (eventType == 0xC1) 
        {
            VoiceOff(S.minNote + ReadByte());
        } 
        else if (eventType == 0xC2) 
        {
            u8 base = S.minNote + ReadByte();
            VoiceOn(base);
            VoiceOn(base + 12);
        } 
        else if (eventType == 0xC3) 
        {
            u8 base = S.minNote + ReadByte();
            VoiceOff(base);
            VoiceOff(base + 12);
        } 
        else if ((eventType & 0xC0) == 0x80) 
        {
            VoiceOn(S.minNote + (eventType & 0x3F));
        } 
        else if ((eventType & 0xC0) == 0x40) 
        {
            VoiceOff(S.minNote + (eventType & 0x3F));
        }
    }
}

static void AdvanceStream(void)
{
    if (!FileReader_IsEOF(&S.reader)) S.deltaRemaining = ReadDelta();
    else                              S.playing = 0;
}


s32 PKMF_Init(const u8 *data, u32 dataSize)
{
    FileReader_Init(&S.reader, data, dataSize);

    if (dataSize < 12) return -1;

    u8 magic[4];
    FileReader_ReadBytes(&S.reader, magic, 4);
    if (magic[0] != 'P' || magic[1] != 'K' || magic[2] != 'M' || magic[3] != 'F')
        return -1;

    u16 ticksPerBeat  = FileReader_ReadU16(&S.reader);
    u32 tempoMicroSec = FileReader_ReadU32(&S.reader);

    if (ticksPerBeat == 0 || tempoMicroSec == 0) return -1;

    S.minNote  = FileReader_ReadU8(&S.reader);
    u8 maxNote = FileReader_ReadU8(&S.reader);

    if (maxNote >= PKMF_MAX_NOTES) return -1;

    for (u8 note = 0; note <= maxNote; note++) 
        noteLUT[note] = NoteToPhaseInc(note);

    S.tickRate        = (u32)ticksPerBeat * PKMF_TICK_RATE_SCALE;
    S.tempoMicroSec   = tempoMicroSec;
    S.tickAccumulator = 0;

    S.lfsr      = 0x7FFF;
    S.percDelay = 0;

    for (s32 i = 0; i < PKMF_MAX_VOICES; i++) 
    {
        S.voices[i].phase    = 0;
        S.voices[i].phaseInc = 0;
        S.voices[i].note     = 0;
        S.voices[i].active   = 0;
    }

    S.playing        = 1;
    S.deltaRemaining = ReadDelta();

    while (S.deltaRemaining == 0 && S.playing)
    {
        ProcessEvents();
        AdvanceStream();
    }

    return 0;
}

u32 PKMF_IsPlaying() { return S.playing; }


s8 PKMF_GenerateSample()
{
    if (S.playing) 
    {
        S.tickAccumulator += S.tickRate;

        while (S.tickAccumulator >= S.tempoMicroSec) 
        {
            S.tickAccumulator -= S.tempoMicroSec;

            if (S.deltaRemaining > 0) 
                S.deltaRemaining--;

            while (S.deltaRemaining == 0 && S.playing) 
            {
                ProcessEvents();
                AdvanceStream();
            }
        }
    }

    s16 mix = 0;

    for (u32 i = 0; i < PKMF_MAX_VOICES; i++) 
    {
        Voice *voice = &S.voices[i];
        if (voice->active)
        {
            voice->phase += voice->phaseInc;
            mix += (s8)(voice->phase >> 8) >> 1;
        }
    }

    if (S.percDelay > 0)
    {
        u16 feedback = (S.lfsr ^ (S.lfsr >> 4)) & 1;
        S.lfsr       = (S.lfsr >> 1) | (feedback << 12);
            
        s8 vol = (s8)(S.percDelay >> 2);
        mix += (S.lfsr & 1) ? vol : -vol;

        S.percDelay--;
    }

    if (mix >  127) mix =  127;
    if (mix < -128) mix = -128;

    return (s8)mix;
}