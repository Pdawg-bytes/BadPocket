#pragma once
#include "common.h"
#include "reader.h"

#define PKMF_SAMPLE_RATE 8000
#define PKMF_MAX_VOICES  6
#define PKMF_PERC_DECAY  400
#define PKMF_MAX_NOTES   128

#define PKMF_TICK_RATE_SCALE (1000000 / PKMF_SAMPLE_RATE)


s32 PKMF_Init(const u8 *data, u32 dataSize);
u32 PKMF_IsPlaying();

s8  PKMF_GenerateSample();