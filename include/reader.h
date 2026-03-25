#pragma once
#include "common.h"

typedef struct 
{
    const u8 *data;
    const u8 *dataEnd;
} FileReader;


static inline u8 ReadROMByte(const u8 *addr)
{
    u32 ptr  = (u32)addr;
    u16 half = *((const u16 *)(ptr & ~1));
    
    return (ptr & 1) 
        ? (u8)(half >> 8) 
        : (u8)(half & 0xFF);
}


void FileReader_Init(FileReader *reader, const u8 *data, u32 size);

u8   FileReader_IsEOF(FileReader *reader);

u8   FileReader_ReadU8(FileReader *reader);
u16  FileReader_ReadU16(FileReader *reader);
u32  FileReader_ReadU32(FileReader *reader);

void FileReader_ReadBytes(FileReader *reader, u8 *dest, u32 count);