#pragma once
#include "common.h"
#include "reader.h"

#define TILE_SIZE 8
#define TILES_X 4
#define TILES_Y 4
#define TILES_PER_FRAME 16

#define TILE_X_POS(t) (((t) &  3) << 3)
#define TILE_Y_POS(t) (((t) >> 2) << 3)

#define FLAG_HFLIP  0x01
#define FLAG_VFLIP  0x02
#define FLAG_INVERT 0x04

typedef struct 
{
    u16 dict1Size;
    u16 dict2Size;
    u32 frameCount;
    u32 currentFrame;
    const u8 *dict1;
    const u8 *dict2;
    
    s16 prevIndex[TILES_PER_FRAME];
    u8  prevFlags[TILES_PER_FRAME];
    u8  prevLevel2[TILES_PER_FRAME];
    
    FileReader reader;
} DecoderState;


s32 PKVD_Init(DecoderState *state, const u8 *data, u32 dateSize);
s32 PKVD_DecodeFrame(DecoderState *state, u8 *screen);