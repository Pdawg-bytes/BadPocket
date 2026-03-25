#include "common.h"
#include "assets.h"
#include "pocketlib.h"
#include "synth.h"
#include "pkvd.h"

static u8 screen[0x80];


int PushSample()
{
    s8 sample     = PKMF_GenerateSample();
    IOCTL_DASOUND = ((u32)(u8)sample << 8);
    return 0;
}

__attribute__((noinline))
static void Display(void)
{
    u32 *src = (u32*)screen;
    volatile u32 *dst = (volatile u32*)LCD_VRAM_ADRS;

    asm volatile
    (
        "ldmia %0!, {r0-r3}\n"
        "stmia %1!, {r0-r3}\n"

        "ldmia %0!, {r0-r3}\n"
        "stmia %1!, {r0-r3}\n"

        "ldmia %0!, {r0-r3}\n"
        "stmia %1!, {r0-r3}\n"

        "ldmia %0!, {r0-r3}\n"
        "stmia %1!, {r0-r3}\n"

        "ldmia %0!, {r0-r3}\n"
        "stmia %1!, {r0-r3}\n"

        "ldmia %0!, {r0-r3}\n"
        "stmia %1!, {r0-r3}\n"

        "ldmia %0!, {r0-r3}\n"
        "stmia %1!, {r0-r3}\n"

        "ldmia %0!, {r0-r3}\n"
        "stmia %1!, {r0-r3}\n"
        : "+r"(src), "+r"(dst)
        :
        : "r0","r1","r2","r3","memory"
    );
}


int main()
{
    PocketInit();

    DecoderState decoder;

    u32 videoSize = ASSET_SIZE(asset_video);
    if (PKVD_Init(&decoder, asset_video.start, videoSize) != 0) 
    {
        PocketExit();
        return -1;
    }

    u32 audioSize = ASSET_SIZE(asset_audio);
    if (PKMF_Init(asset_audio.start, audioSize) != 0) 
    {
        PocketExit();
        return -1;
    }
    UserFIQ = PushSample;
    SoundStart();

    while (!(PAD_STATUS & PAD_BUTTON)) 
    {
        if (PKVD_DecodeFrame(&decoder, screen) != 0)
            break;

        Display();
        VSync();
    }
    
    PocketExit();
    return 0;
}