#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdlib.h>
typedef uint8_t u8; typedef uint16_t u16; typedef uint32_t u32; typedef uint64_t u64;
typedef int Result; typedef int Handle; typedef int LightLock; typedef void* Thread;
#define R_FAILED(r) ((r)<0)
#define R_SUCCEEDED(r) ((r)>=0)
enum {SELECT_OUT1,SIZE_QVGA,CONTEXT_A,OUTPUT_RGB_565,FRAME_RATE_15,PORT_CAM1,SELECT_NONE,KEY_B=8,KEY_START=16};
#define linearAlloc malloc
#define linearFree free
#define LightLock_Init(p) ((void)0)
#define LightLock_Lock(p) ((void)0)
#define LightLock_Unlock(p) ((void)0)
#define camInit() mockInit()
#define CAMU_SetSize(...) 0
#define CAMU_SetOutputFormat(...) 0
#define CAMU_SetFrameRate(...) 0
#define CAMU_SetTrimming(...) 0
#define CAMU_GetMaxBytes(p,...) (*(p)=4096,0)
#define CAMU_SetTransferBytes(...) 0
#define CAMU_Activate(...) 0
#define CAMU_SetAutoExposure(...) 0
#define CAMU_ClearBuffer(...) 0
#define CAMU_SetReceiving(p,f,...) mockReceive(p,f)
#define CAMU_StartCapture(...) mockStart()
#define svcWaitSynchronization(h,t) mockWait(h,t)
#define svcCloseHandle(h) mockClose(h)
#define CAMU_StopCapture(...) mockStop()
#define camExit() mockExit()
extern int done,button;
extern u64 fakeTime;
#define threadJoin(...) (done?0:0x09401BFE)
#define threadFree(...) ((void)0)
#define threadCreate(...) ((void*)1)
#define aptMainLoop() true
#define hidScanInput() ((void)0)
#define hidKeysDown() button
#define osGetTime() fakeTime
#define gspWaitForVBlank() (fakeTime+=16)

int mockInit(void);
int mockReceive(Handle *event,void *frame);
int mockWait(Handle event,u64 timeout);
int mockStart(void);
int mockErrorEvent(Handle *event);
#define CAMU_GetBufferErrorInterruptEvent(p,...) mockErrorEvent(p)
int mockClose(Handle event);
int mockStop(void);
void mockExit(void);
