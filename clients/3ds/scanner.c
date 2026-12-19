#include <3ds.h>
#include <stdatomic.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>
#include "quirc/quirc.h"

enum { Width=320, Height=240, Pixels=Width*Height };
enum Phase { Opening, Configuring, Activating, Starting, Waiting, Decoding, Closing };
static const char *const phases[]={
    "Opening camera","Setting up camera","Activating outer camera","Starting video",
    "Waiting for camera frame","Reading QR code","Closing camera"
};

// Storage outlives the scan screen. A slow camera service can finish after B
// returns to Connect. Only the worker owns capture handles and DMA memory.
static Thread worker;
static atomic_bool cancelScan;
static atomic_uint phase,sequence;
static atomic_uint cameraError;
static atomic_uint cameraStep;
static LightLock previewLock;
static u16 preview[Pixels];
static char decoded[80];
static atomic_bool decodedReady;
static const char *outcome;
static char cameraMessage[96];
void drawCamera(const u16 *pixels,const char *stage,unsigned pulse);


enum {
    CamOK = 0,
    CamInit,
    CamConfigure,
    CamActivate,
    CamClear,
    CamReceive,
    CamStart,
    CamWait
};

#define CAM_CHECK(step, expression) do { \
    Result r = (expression); \
    if (R_FAILED(r)) { \
        cameraError = (unsigned)r; \
        cameraStep = (step); \
        goto done; \
    } \
} while (0)

static bool validPairingQr(const u8 *payload,int length){
    if(length<4 || length>=80 || memcmp(payload,"DX1|",4) || memchr(payload,0,length))return false;
    char text[80];
    memcpy(text,payload,length);text[length]=0;
    char *host=text+4,*port=strchr(host,'|');
    char *secret=port?strchr(port+1,'|'):NULL;
    if(!secret || strlen(secret+1)!=32)return false;
    *port++=0;*secret++=0;
    unsigned octets[4];char tail;
    if(sscanf(host,"%u.%u.%u.%u%c",&octets[0],&octets[1],&octets[2],&octets[3],&tail)!=4)return false;
    for(int i=0;i<4;i++)if(octets[i]>255)return false;
    if(!(octets[0]==10 || (octets[0]==192 && octets[1]==168) ||
         (octets[0]==172 && octets[1]>=16 && octets[1]<=31)))return false;
    if(!*port || strspn(port,"0123456789")!=strlen(port))return false;
    long number=strtol(port,NULL,10);
    if(number<1024 || number>65535)return false;
    return strspn(secret,"0123456789abcdefABCDEF")==32;
}

static void capture(void *unused){
    (void)unused;
    outcome="Camera unavailable. Try manual pairing.";
    Result initResult = camInit();
    if (R_FAILED(initResult)) {
        cameraStep = CamInit;
        cameraError = (unsigned)initResult;
        return;
    }
    bool active=false,started=false;
    struct quirc *scanner=quirc_new();
    struct quirc_code *code=malloc(sizeof *code);
    struct quirc_data *data=malloc(sizeof *data);
    u16 *frame=linearAlloc(Pixels*sizeof *frame);
    Handle ready=0,bufferError=0;
    u32 unit;
    phase=Configuring;
    if (cancelScan) {
        outcome = "Camera cancelled during setup.";
        goto done;
    }

    if (!scanner || !code || !data || !frame) {
        outcome = "Camera setup: memory allocation failed.";
        goto done;
    }

    if (quirc_resize(scanner, Width, Height) != 0) {
        outcome = "Camera setup: QR decoder allocation failed.";
        goto done;
    }
    CAM_CHECK(CamConfigure,
        CAMU_SetSize(SELECT_OUT1,SIZE_QVGA,CONTEXT_A));

    CAM_CHECK(CamConfigure,
        CAMU_SetOutputFormat(
            SELECT_OUT1,OUTPUT_RGB_565,CONTEXT_A));

    CAM_CHECK(CamConfigure,
        CAMU_SetFrameRate(SELECT_OUT1,FRAME_RATE_15));

    CAM_CHECK(CamConfigure,
        CAMU_SetTrimming(PORT_CAM1,false));

    CAM_CHECK(CamConfigure,
        CAMU_GetMaxBytes(&unit,Width,Height));

    CAM_CHECK(CamConfigure,
    CAMU_SetTransferBytes(
        PORT_CAM1, unit, Width, Height));

    phase = Activating;

    if (cancelScan)
        goto done;

    CAM_CHECK(CamActivate,
        CAMU_Activate(SELECT_OUT1));

    active = true;
    phase = Starting;
    CAMU_SetAutoExposure(SELECT_OUT1,true);
    if (cancelScan)
    goto done;

    CAM_CHECK(CamReceive,CAMU_GetBufferErrorInterruptEvent(&bufferError,PORT_CAM1));
    CAM_CHECK(CamClear,CAMU_ClearBuffer(PORT_CAM1));
    // Arm DMA before capture, then queue the next frame before decoding.
    CAM_CHECK(CamReceive,CAMU_SetReceiving(&ready,frame,PORT_CAM1,Pixels*sizeof(u16),unit));
    CAM_CHECK(CamStart,CAMU_StartCapture(PORT_CAM1));
    started=true;
    unsigned recoveries=0;
    while(!cancelScan){
        phase=Waiting;
        u64 waitStart=osGetTime();
        Result result=0;
        bool interrupted=false;
        do {
            // A completed frame wins even if a later sensor frame overflowed.
            result=svcWaitSynchronization(ready,20000000LL);
            if(cancelScan)goto done;
            if(result==0)break;
            if((unsigned)result!=0x09401BFEu){
                cameraError=(unsigned)result;cameraStep=CamWait;goto done;
            }
            interrupted=svcWaitSynchronization(bufferError,0)==0;
            if(interrupted || osGetTime()-waitStart>=3000)break;
        }while(true);
        if(result!=0){
            // The camera can stop capture on an overflow while QR decoding is
            // busy. Re-arm and restart instead of treating that as a bad QR.
            if(recoveries++>=2){
                cameraError=(unsigned)result;cameraStep=CamWait;goto done;
            }
            CAM_CHECK(CamStart,CAMU_StopCapture(PORT_CAM1));
            started=false;
            svcCloseHandle(ready);ready=0;
            CAM_CHECK(CamClear,CAMU_ClearBuffer(PORT_CAM1));
            CAM_CHECK(CamReceive,CAMU_SetReceiving(&ready,frame,PORT_CAM1,Pixels*sizeof(u16),unit));
            CAM_CHECK(CamStart,CAMU_StartCapture(PORT_CAM1));
            started=true;
            continue;
        }
        recoveries=0;
        svcCloseHandle(ready);ready=0;

        LightLock_Lock(&previewLock);
        memcpy(preview,frame,sizeof preview);
        LightLock_Unlock(&previewLock);
        sequence++;

        // Copy all pixels before rearming the same DMA buffer. Decoding only
        // accesses the decoder image after that point.
        u8 *gray=quirc_begin(scanner,NULL,NULL);
        for(int i=0;i<Pixels;i++){
            u16 c=frame[i];
            unsigned r=(c>>11)&31,g=(c>>5)&63,b=c&31;
            gray[i]=(u8)((r*299+g*587/2+b*114)/125);
        }
        CAM_CHECK(CamReceive,CAMU_SetReceiving(&ready,frame,PORT_CAM1,Pixels*sizeof(u16),unit));
        phase=Decoding;
        quirc_end(scanner);
        for(int i=0;i<quirc_count(scanner) && !cancelScan;i++){
            quirc_extract(scanner,i,code);
            if(quirc_decode(code,data)!=QUIRC_SUCCESS)continue;
            if(!validPairingQr(data->payload,data->payload_len))continue;
            memcpy(decoded,data->payload,data->payload_len);
            decoded[data->payload_len]=0;
            decodedReady=true;
            outcome=NULL;
            goto done;
        }
        // No QR, unrelated QR and failed decode all continue with the next frame.
    }
done:
    phase=Closing;
    if(started)CAMU_StopCapture(PORT_CAM1);
    if(active)CAMU_Activate(SELECT_NONE);
    if(ready)svcCloseHandle(ready);
    if(bufferError)svcCloseHandle(bufferError);
    camExit();
    if(frame)linearFree(frame);
    free(code);free(data);
    if(scanner)quirc_destroy(scanner);
}

// Kernel timeout 0x09401BFE is nonnegative. R_SUCCEEDED accepts it,
// so polling completion must require the exact success result.
static bool finished(void){return worker && threadJoin(worker,0)==0;}
// Never free DMA memory or terminate the worker from another thread. Normal
// cancellation completes within one 20ms wait. A stalled service remains owned
// by the worker until it returns or the operating system closes the process.
bool cameraStop(void){
    cancelScan=true;
    if(!worker)return true;
    if(threadJoin(worker,500000000LL)!=0)return false;
    threadFree(worker);worker=NULL;
    memset(decoded,0,sizeof decoded);
    return true;
}
const char *scanPairing(char payload[80]){
    if(worker){
        if(!finished())return "Camera busy. Use manual pairing.";
        threadFree(worker);worker=NULL;
    }
    cancelScan=false;phase=Opening;sequence=0;decodedReady=false;
    payload[0]=0;
    outcome="Camera finished without a pairing code.";
    memset(decoded,0,sizeof decoded);
    LightLock_Init(&previewLock);
    drawCamera(NULL,phases[Opening],0);
    cameraError = 0;
    cameraStep = CamOK;
    worker=threadCreate(capture,NULL,96*1024,0x31,-2,false);
    if(!worker)return "Camera worker unavailable.";
    u64 start=osGetTime(),drawn=start;
    while(aptMainLoop()){
        if(cancelScan && !worker)return "Camera interrupted. Pair again.";
        hidScanInput();
        if(hidKeysDown()&(KEY_B|KEY_START)){cancelScan=true;return "Camera cancelled.";}
        if (finished()) {
            threadFree(worker);
            worker = NULL;

            if(cancelScan){
                memset(decoded,0,sizeof decoded);
                return "Camera cancelled.";
            }
            if (cameraStep != CamOK) {
                snprintf(cameraMessage, sizeof cameraMessage,
                        "Camera step %u error 0x%08X",
                        (unsigned)cameraStep,
                        (unsigned)cameraError);
                memset(decoded, 0, sizeof decoded);
                return cameraMessage;
            }

            if (decodedReady && !outcome && decoded[0]) {
                memcpy(payload, decoded, sizeof decoded);
            } else if (!outcome) {
                outcome="Camera finished without a pairing code.";
            }

            memset(decoded, 0, sizeof decoded);
            return outcome;
        }
        unsigned current=sequence,stage=phase;
        u64 now=osGetTime();
        if(now-drawn>=66){
            // Snapshot only while copying. No UI or camera IPC under this lock.
            static u16 snapshot[Pixels];
            if(current){
                LightLock_Lock(&previewLock);
                memcpy(snapshot,preview,sizeof snapshot);
                LightLock_Unlock(&previewLock);
            }
            drawCamera(current?snapshot:NULL,cancelScan?"Closing camera":phases[stage],(now-start)/200);
            drawn=now;
        }else gspWaitForVBlank();
    }
    cancelScan=true;return "Camera cancelled.";
}
