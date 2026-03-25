#pragma once

#ifndef NULL
#define NULL	((void*)0)
#endif

#ifndef	CLOCK_SPEED
#define	CLOCK_SPEED	CLOCK_8M
#endif

#ifndef	FPS
#define	FPS			30
#endif

#ifndef	SOUND_FREQ
#define	SOUND_FREQ	8000
#endif


#define PAD_BUTTON	0x1
#define PAD_RIGHT	0x2
#define PAD_LEFT	0x4
#define PAD_DOWN	0x8
#define PAD_UP		0x10

#define	PAD_STATUS	((IRQ_STATUS_RAW) & 0x1F)


#define	LCD_ON		0x40
#define	LCD_OFF		0x00
#define	LCD_64HZ	0x10
#define	LCD_32HZ	0x20
#define	LCD_16HZ	0x30
#define	LCD_CPEN	0x08

#define LCD_MODE				*((volatile unsigned int *)0xD000000)
#define LCD_VRAM(_line_)		*((volatile unsigned int *)(0xD000100+(_line_ << 2)))
#define LCD_VRAM_ADRS			(volatile unsigned int *)0xD000100


#define CLOCK_62_5K				0x1
#define CLOCK_125K				0x2
#define CLOCK_250K				0x3
#define CLOCK_500K				0x4
#define CLOCK_1M				0x5
#define CLOCK_2M				0x6
#define CLOCK_4M				0x7
#define CLOCK_8M				0x8

#define TICK_PER_SEC			(15625 << CLOCK_SPEED)
#define TICK_PER_FRAME			((TICK_PER_SEC + FPS/2) / FPS)

#define TIMER_RELOAD_COUNT		65535

#define TIMER0_START()			*((volatile unsigned int *)(0xA800008)) |=  0x4
#define TIMER1_START()			*((volatile unsigned int *)(0xA800018)) |=  0x4
#define TIMER2_START()			*((volatile unsigned int *)(0xA800028)) |=  0x4
#define TIMER0_STOP()			*((volatile unsigned int *)(0xA800008)) &= ~0x4
#define TIMER1_STOP()			*((volatile unsigned int *)(0xA800018)) &= ~0x4
#define TIMER2_STOP()			*((volatile unsigned int *)(0xA800028)) &= ~0x4
#define TIMER0_SETCOUNT(_x_)	*((volatile unsigned int *)(0xA800000)) = (_x_)
#define TIMER1_SETCOUNT(_x_)	*((volatile unsigned int *)(0xA800010)) = (_x_)
#define TIMER2_SETCOUNT(_x_)	*((volatile unsigned int *)(0xA800020)) = (_x_)


#define FIQ_COMM			0x40
#define IRQ_TIMER0			0x80
#define IRQ_TIMER1			0x100
#define IRQ_RTC				0x200
#define IRQ_BATTERY			0x400
#define IRQ_PSCOMM			0x800
#define IRQ_INFRARED		0x1000
#define FIQ_TIMER2			0x2000

#define IRQ_STATUS			*((volatile unsigned int *)(0xA000000))
#define IRQ_STATUS_RAW		*((volatile unsigned int *)(0xA000004))
#define IRQ_ENABLE			*((volatile unsigned int *)(0xA000008))
#define IRQ_DISABLE			*((volatile unsigned int *)(0xA00000c))
#define IRQ_CLEAR			*((volatile unsigned int *)(0xA000010))

#define IRQ_DISABLE_ALL()	IRQ_DISABLE = 0x3FFF;


#define IOCTL_CONFIG			*((volatile unsigned int *)0xD800000)
#define IOCTL_OFF				*((volatile unsigned int *)0xD800004)
#define IOCTL_ON				*((volatile unsigned int *)0xD800008)
#define IOCTL_DAC				*((volatile unsigned int *)0xD800010)
#define IOCTL_DASOUND			*((volatile unsigned int *)0xD800014)
#define IOCTL_BATTERY			*((volatile unsigned int *)0xD800020)

#define IOCTL_LED				0x02
#define IOCTL_SPEAKER			0x20
#define IOCTL_IRDA				0x40


void	*SetCallbacks(int index, void (*function));
int		SetCpuSpeed(int speed);
int		PrepareExecute(int flag, int dir_index, int param);
void	DoExecute(int snapshot_flag);
void	SetComOnOff(int flag);
int		GetDirIndex(void);

void	IntIRQ(void);
void	IntFIQ(void);

void	(*UserIRQ)(void);
int		(*UserFIQ)(void);



volatile int	NextFrame;
static volatile unsigned int	tickAccumulator = 0;

void IRQ_Handler(void)
{
	int	status;

	status = IRQ_STATUS;
	status &= IRQ_ENABLE;
	status &= ~(FIQ_TIMER2 | FIQ_COMM);

	if (status & IRQ_TIMER0)
	{
		tickAccumulator += TIMER_RELOAD_COUNT;
		while (tickAccumulator >= TICK_PER_FRAME)
		{
			tickAccumulator -= TICK_PER_FRAME;
			NextFrame++;
		}
	}

	if (UserIRQ)
		UserIRQ();

	IRQ_CLEAR = status;
}


void SoundStart(void)
{
	IOCTL_ON = IOCTL_SPEAKER;
	IOCTL_DAC = 1;

	TIMER2_SETCOUNT((15625 << CLOCK_SPEED) / SOUND_FREQ);
	TIMER2_START();
}

void FIQ_Handler(void)
{
	if (UserFIQ)
		UserFIQ();

	IRQ_CLEAR = FIQ_TIMER2;
}


void VSync(void)
{
	while (!NextFrame);
	NextFrame = 0;
}


void PocketInit(void)
{
	SetCpuSpeed(CLOCK_SPEED);
	IRQ_DISABLE_ALL();

	UserIRQ = NULL;
	UserFIQ = NULL;

	NextFrame = 0;
	tickAccumulator = 0;

	SetCallbacks(1, IntIRQ);
	SetCallbacks(2, IntFIQ);

	IRQ_CLEAR  = IRQ_TIMER0 | FIQ_TIMER2;
	IRQ_ENABLE = IRQ_TIMER0 | FIQ_TIMER2;

	TIMER0_SETCOUNT(TIMER_RELOAD_COUNT);
	TIMER0_START();

	while (PAD_STATUS & PAD_BUTTON);
}


void PocketExit(void)
{
	SetComOnOff(0);
	TIMER0_STOP();
	TIMER2_STOP();
	IRQ_DISABLE_ALL();
	IRQ_ENABLE = IRQ_RTC | IRQ_PSCOMM;

	while (PAD_STATUS & PAD_BUTTON);

	PrepareExecute(1, 0, GetDirIndex() | 0x30);
	DoExecute(0);
}