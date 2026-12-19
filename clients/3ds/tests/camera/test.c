// Exercise the real capture loop with deterministic DMA and decoder events.
#include <assert.h>
#include <stdio.h>
#include "../../scanner.c"
int done,button;
u64 fakeTime;
static int sessions,handles,frames,target,cancelAfter,decodeMode,delay;
static bool stalled,failReceive,overflow;
static int interruptions,restarts,errorHandles;
static const char good[]="DX1|192.168.1.2|8000|0123456789ABCDEF0123456789ABCDEF";
int mockInit(void){sessions++;return 0;}
int mockReceive(Handle *event,void *frame){
    if(failReceive)return -1;
    assert(handles==0);
    assert(frame!=NULL);
    *event=1;handles++;return 0;
}
int mockErrorEvent(Handle *event){*event=2;errorHandles++;return 0;}
int mockStart(void){if(overflow){overflow=false;restarts++;}return 0;}
int mockWait(Handle event,u64 timeout){
    (void)timeout;
    if(event==2)return overflow?0:0x09401BFE;
    if(overflow)return 0x09401BFE;
    fakeTime+=20;
    if(stalled || delay-->0)return 0x09401BFE;
    frames++;fakeTime+=67;
    if(cancelAfter && frames>=cancelAfter)cancelScan=true;
    return 0;
}
int mockClose(Handle event){if(event==2){assert(errorHandles==1);errorHandles--;return 0;}assert(event==1 && handles==1);handles--;return 0;}
int mockStop(void){return 0;}
void mockExit(void){assert(sessions==1 && handles<=1);sessions--;}
void drawCamera(const u16 *pixels,const char *stage,unsigned pulse){
    (void)pixels;(void)stage;(void)pulse;
}
struct quirc *quirc_new(void){return calloc(1,1);}
void quirc_destroy(struct quirc *q){free(q);}
int quirc_resize(struct quirc *q,int w,int h){(void)q;(void)w;(void)h;return 0;}
uint8_t *quirc_begin(struct quirc *q,int *w,int *h){
    (void)q;(void)w;(void)h;
    static uint8_t image[Pixels];return image;
}
void quirc_end(struct quirc *q){(void)q;if(interruptions>0){overflow=true;interruptions--;}}
int quirc_count(const struct quirc *q){(void)q;return frames>=target || decodeMode?1:0;}
void quirc_extract(const struct quirc *q,int index,struct quirc_code *code){(void)q;(void)index;(void)code;}
quirc_decode_error_t quirc_decode(const struct quirc_code *code,struct quirc_data *data){
    (void)code;
    if(decodeMode==1 && frames<target)return QUIRC_ERROR_DATA_ECC;
    const char *value=(decodeMode==2 && frames<target)?"https://example.com":
        (decodeMode==3 && frames<target)?"DX1|invalid|8000|0123456789ABCDEF0123456789ABCDEF":good;
    data->payload_len=strlen(value);memcpy(data->payload,value,data->payload_len);
    return QUIRC_SUCCESS;
}
static void reset(void){
    assert(!sessions && !handles && !errorHandles);
    cancelScan=false;decodedReady=false;cameraStep=0;cameraError=0;sequence=0;
    memset(decoded,0,sizeof decoded);
    fakeTime=0;frames=0;target=1200;cancelAfter=0;decodeMode=0;delay=0;
    stalled=false;failReceive=false;overflow=false;interruptions=0;restarts=0;
}
int main(void){
    for(int mode=0;mode<4;mode++){
        reset();decodeMode=mode;delay=3;capture(NULL);
        assert(!outcome && decodedReady && !strcmp(decoded,good));
        assert(frames==1200 && fakeTime>60000 && sequence==1200);
        assert(!sessions && !handles);
    }
    reset();cancelAfter=10;capture(NULL);
    assert(cancelScan && !decodedReady && !sessions && !handles);
    reset();target=2;capture(NULL);
    assert(decodedReady && sequence==2 && !sessions && !handles);
    reset();target=8;interruptions=3;capture(NULL);
    assert(decodedReady && frames==8 && restarts==3 && !sessions && !handles && !errorHandles);
    reset();cancelAfter=3;interruptions=2;capture(NULL);
    assert(cancelScan && !decodedReady && !sessions && !handles && !errorHandles);
    reset();target=2;capture(NULL);
    assert(decodedReady && !sessions && !handles && !errorHandles);
    reset();stalled=true;capture(NULL);
    assert(cameraStep==CamWait && !decodedReady && !sessions && !handles);
    reset();failReceive=true;capture(NULL);
    assert(cameraStep==CamReceive && !decodedReady && !sessions && !handles);
    worker=(void*)1;done=0;assert(!finished());
    assert(!cameraStop() && worker!=NULL && cancelScan);
    done=1;assert(finished());assert(cameraStop() && worker==NULL);
    assert(cameraStop());
    assert(!validPairingQr((const u8*)"DX1|",4));
    assert(!validPairingQr((const u8*)"DX1|192.168.1.2|70000|0123456789ABCDEF0123456789ABCDEF",52));
    puts("Passed capture, decoding, cancellation, reopen and completion checks");
}
