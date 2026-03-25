#include "reader.h"

void FileReader_Init(FileReader *reader, const u8 *data, u32 size) 
{
    reader->data     = data;
    reader->dataEnd = data + size;
}

u8 FileReader_IsEOF(FileReader *reader) 
{
    return reader->data >= reader->dataEnd;
}


u8 FileReader_ReadU8(FileReader *reader) 
{
    u8 val = ReadROMByte(reader->data);
    reader->data++;
    return val;
}

u16 FileReader_ReadU16(FileReader *reader) 
{
    u32 addr = (u32)reader->data;
    
    if ((addr & 1) == 0) 
    {
        u16 val = *((const u16 *)reader->data);
        reader->data += 2;
        return val;
    } 
    else 
    {
        u16 val  = FileReader_ReadU8(reader);
        val     |= (u16)FileReader_ReadU8(reader) << 8;
        return val;
    }
} 

u32 FileReader_ReadU32(FileReader *reader) 
{
    u32 val  = FileReader_ReadU16(reader);
    val     |= (u32)FileReader_ReadU16(reader) << 16;
    return val;
}


void FileReader_ReadBytes(FileReader *reader, u8 *dest, u32 count) 
{
    for (u32 i = 0; i < count; i++) 
        dest[i] = FileReader_ReadU8(reader);
}