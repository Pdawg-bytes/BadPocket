#include "pkvd.h"

static u8 bitReverseLUT[256];


static void PKVD_InitLUT() 
{
    for (s32 i = 0; i < 256; i++) 
    {
        u8 b = (u8)i;
        b = (u8)(((b & 0xF0) >> 4) | ((b & 0x0F) << 4));
        b = (u8)(((b & 0xCC) >> 2) | ((b & 0x33) << 2));
        b = (u8)(((b & 0xAA) >> 1) | ((b & 0x55) << 1));
        bitReverseLUT[i] = b;
    }
}

static u8 BitReverse(u8 val) 
{
    return bitReverseLUT[val];
}


static void PKVD_RenderTile(const u8 *tileData, u8 flags, u32 tileX, u32 tileY, u8 *screen) 
{
    u8 hflip  =  (flags & FLAG_HFLIP);
    u8 vflip  =  (flags & FLAG_VFLIP);
    u8 invert = !(flags & FLAG_INVERT);

    for (u32 y = 0; y < TILE_SIZE; y++) 
    {
        u32 srcY = vflip ? (TILE_SIZE - 1 - y) : y;
        u8 row   = ReadROMByte(&tileData[srcY]);
        
        if (hflip)  row = BitReverse(row);
        if (invert) row = ~row;
        
        u32 screenY     = tileY + y;
        u32 screenXByte = tileX >> 3;
        u32 screenXBit  = tileX & 7;
        
        u8 *screenRow = screen + (screenY * 4);
        screenRow[screenXByte] = row;
    }
}


s32 PKVD_Init(DecoderState *state, const u8 *data, u32 dataSize) 
{
    PKVD_InitLUT();
    
    FileReader_Init(&state->reader, (u8*)data, dataSize);
    
    u8 magic[4];
    FileReader_ReadBytes(&state->reader, magic, 4);
    if (magic[0] != 'P' || magic[1] != 'K' || magic[2] != 'V' || magic[3] != 'D')
        return -1;
    
    u16 width   = FileReader_ReadU16(&state->reader);
    u16 height  = FileReader_ReadU16(&state->reader);
    // other tile sizes are not supported here but we have to consume it anyways.
    u8 tileSize = FileReader_ReadU8(&state->reader);

    state->dict1Size    = FileReader_ReadU16(&state->reader);
    state->dict2Size    = FileReader_ReadU16(&state->reader);
    state->frameCount   = FileReader_ReadU32(&state->reader);
    state->currentFrame = 0;
    
    state->dict1 = state->reader.data;
    state->dict2 = state->dict1 + (state->dict1Size * TILE_SIZE);
    
    state->reader.data += (state->dict1Size * TILE_SIZE);
    state->reader.data += (state->dict2Size * TILE_SIZE);
    
    for (s32 i = 0; i < TILES_PER_FRAME; i++) 
    {
        state->prevIndex[i]  = -1;
        state->prevFlags[i]  = 0;
        state->prevLevel2[i] = 0;
    }
    
    return 0;
}

s32 PKVD_DecodeFrame(DecoderState *state, u8 *screen) 
{
    if (state->currentFrame >= state->frameCount) return -1;

    u16 changeMask = FileReader_ReadU16(&state->reader);
    u16 level2Mask = FileReader_ReadU16(&state->reader);
    
    for (u32 t = 0; t < TILES_PER_FRAME; t++) 
    {
        s16 index;
        u8  flags;
        u8  level2;
        
        if ((changeMask >> t) & 1) 
        {
            level2 = (level2Mask >> t) & 1;

            index = level2 
                ? (s16)FileReader_ReadU16(&state->reader) 
                : (s16)FileReader_ReadU8(&state->reader);

            flags = FileReader_ReadU8(&state->reader);
            
            state->prevIndex[t]  = index;
            state->prevFlags[t]  = flags;
            state->prevLevel2[t] = level2;
        } 
        else 
        {
            index  = state->prevIndex[t];
            flags  = state->prevFlags[t];
            level2 = state->prevLevel2[t];
        }
        
        const u8 *tileData = (level2 ? state->dict2 : state->dict1) + (index << 3);
        
        u32 tileX = TILE_X_POS(t);
        u32 tileY = TILE_Y_POS(t);
        
        PKVD_RenderTile(tileData, flags, tileX, tileY, screen);
    }
    
    state->currentFrame++;
    return 0;
}