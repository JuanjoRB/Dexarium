#include <assert.h>
#include <stdio.h>
#define socket testSocket
#define connect testConnect
#define close testClose
#define fcntl testFcntl
#define poll testPoll
#define send testSend
#define recv testRecv
#include "../../network.c"
#include "../../title_layout.h"

// Optional hooks also exercise receiveReturn with the same platform stubs.
static ssize_t (*sendHook)(const void*,size_t);
static ssize_t (*receiveHook)(void*,size_t);
static bool (*readHook)(Game,u8*);
static u8 wire[32784+45],response[200];
static u8 stream[525000];
static size_t streamSize,streamPosition,disconnectAfter;
static bool streaming;
static size_t payloadSize,wireSize;
static bool readFailure;
static size_t accumulated,responseSize;
static unsigned epoch;
static bool header,interrupt,corrupt;
static int notifications,closed;
static size_t last,totalSeen;
unsigned linkInterruption(void){return epoch;}
bool aptMainLoop(void){return true;}
bool aptShouldClose(void){return false;}
u64 osGetTime(void){static u64 time;time+=streaming?1:101;return time;}
int PS_GenerateRandomBytes(void *buffer,size_t size){memset(buffer,7,size);return 0;}
bool readGame(Game game,u8 *buffer){
    if(readHook)return readHook(game,buffer);
    if(readFailure)return false;
    memset(buffer,0x55,game.size);
    for(u32 i=32768;i<game.size;i++)buffer[i]=(u8)(i-32768+0x70);
    return true;
}
const char *gameReadError(void){return "Short read: nothing sent.";}
int manualKey(const char pin[7],const uint8_t random[32],LinkPost post,uint8_t out[16]){
    (void)pin;(void)random;(void)post;(void)out;return 400;
}
const char *scanPairing(char payload[80]){(void)payload;return "Unused";}
void swkbdInit(SwkbdState*s,int a,int b,int c){(void)s;(void)a;(void)b;(void)c;}
void swkbdSetPasswordMode(SwkbdState*s,int mode){(void)s;(void)mode;}
void swkbdSetHintText(SwkbdState*s,const char*t){(void)s;(void)t;}
int swkbdInputText(SwkbdState*s,char*t,size_t n){(void)s;(void)t;(void)n;return -1;}
void sendProgress(const char *stage,size_t done,size_t total){
    assert(stage && done<=total);
    if(total){assert(done>=last);last=done;totalSeen=total;}
    notifications++;
}
int testSocket(int a,int b,int c){(void)a;(void)b;(void)c;return 10;}
int testConnect(int fd,const struct sockaddr*a,socklen_t n){(void)fd;(void)a;(void)n;return 0;}
int testClose(int fd){assert(fd==10);closed++;return 0;}
int testFcntl(int fd,int cmd,...){(void)fd;(void)cmd;return 0;}
int testPoll(struct pollfd *fds,nfds_t count,int timeout){
    (void)timeout;assert(count==1);fds->revents=fds->events;return 1;
}
ssize_t testSend(int fd,const void *data,size_t size,int flags){
    (void)fd;(void)flags;
    if(sendHook)return sendHook(data,size);
    if(!header){header=true;return size;}
    size_t part=size>4096?4096:size;
    assert(accumulated+part<=sizeof wire);
    memcpy(wire+accumulated,data,part);accumulated+=part;
    if(interrupt)epoch++;
    return part;
}
ssize_t testRecv(int fd,void *data,size_t size,int flags){
    (void)fd;(void)flags;
    if(receiveHook)return receiveHook(data,size);
    if(streaming){
        if(interrupt)epoch++;
        if(streamPosition>=streamSize || (disconnectAfter && streamPosition>=disconnectAfter))return 0;
        size_t count=streamSize-streamPosition;if(count>size)count=size;if(count>97)count=97;
        memcpy(data,stream+streamPosition,count);streamPosition+=count;return count;
    }
    assert(accumulated==wireSize);
    if(!responseSize){
        u8 input[17]={4},derived[32],digest[32],original[32784];
        memcpy(input+1,key,16);
        mbedtls_sha256(input,sizeof input,derived,0);
        memset(original,0x55,payloadSize);
        for(size_t i=32768;i<payloadSize;i++)original[i]=(u8)(i-32768+0x70);
        mbedtls_sha256(original,payloadSize,digest,0);
        // Verify the existing encrypted envelope includes the entire suffix.
        u8 decoded[32784+17],uploadKey[32];input[0]=3;
        mbedtls_sha256(input,sizeof input,uploadKey,0);
        mbedtls_chachapoly_context upload;mbedtls_chachapoly_init(&upload);
        assert(!mbedtls_chachapoly_setkey(&upload,uploadKey));
        assert(!mbedtls_chachapoly_auth_decrypt(&upload,payloadSize+17,wire,binding,12,wire+29+payloadSize,wire+12,decoded));
        assert(!memcmp(decoded+17,original,payloadSize));mbedtls_chachapoly_free(&upload);
        const char *head="HTTP/1.1 200 OK\r\nContent-Length: 48\r\n\r\n";
        responseSize=strlen(head);memcpy(response,head,responseSize);
        mbedtls_chachapoly_context cipher;mbedtls_chachapoly_init(&cipher);
        assert(!mbedtls_chachapoly_setkey(&cipher,derived));
        assert(!mbedtls_chachapoly_encrypt_and_tag(&cipher,32,wire,binding,12,digest,response+responseSize,response+responseSize+32));
        mbedtls_chachapoly_free(&cipher);
        if(corrupt)response[responseSize+32]^=1;
        responseSize+=48;
    }
    assert(responseSize<=size);memcpy(data,response,responseSize);return responseSize;
}
int main(void){
    for(unsigned title=8;title<14;title++){
    Game game={.id=0x0004000000000000ULL|titles[title].low,.size=titles[title].size,.filename=titles[title].filename};
    payloadSize=game.size;wireSize=game.size+45;
    for(int mode=0;mode<4;mode++){
        accumulated=responseSize=last=totalSeen=0;epoch=0;header=false;
        interrupt=mode==1;corrupt=mode==2;readFailure=mode==3;notifications=closed=0;paired=true;
        bool verified=true;
        const char *result=sendGame(game,&verified);
        assert(verified==(mode==0));
        if(mode==3){assert(closed==0 && accumulated==0 && paired && strstr(result,"Short read"));continue;}
        assert(closed==1 && notifications>=3 && !paired);
        if(mode==0)assert(last==wireSize && totalSeen==wireSize && strstr(result,"Verified"));
        if(mode==1)assert(accumulated==4096 && strstr(result,"interrupted"));
        if(mode==2)assert(strstr(result,"Unverified"));
    }
    }
    // Bounded return replies larger than the old 1 KiB header buffer.
    streaming=true;size_t payload=524288+RETURN_OVERHEAD;u8 *large=malloc(payload);assert(large);
    const char *headerText="HTTP/1.1 200 OK\r\nContent-Length: 524422\r\n\r\n";
    for(unsigned mode=0;mode<5;mode++){
        size_t head=strlen(headerText);memcpy(stream,headerText,head);memset(stream+head,0x6A,payload);
        streamSize=head+payload;streamPosition=0;disconnectAfter=mode==1?1500:0;
        accumulated=0;header=false;epoch=0;interrupt=mode==2;last=totalSeen=0;
        if(mode==3)stream[head-5]='1'; // Declared size mismatch (524421).
        if(mode==4)streamSize=head+10; // Truncated authenticated payload.
        int status=post("return",(u8*)"x",1,large,payload);
        assert((status==200)==(mode==0));if(mode==2)assert(status==-2);
        if(mode==0)for(size_t i=0;i<payload;i++)assert(large[i]==0x6A);
    }
    free(large);
    puts("Passed bounded/fragmented 524422-byte return HTTP replies, disconnect, interruption, wrong length and truncation");
    puts("Passed six VC title-size cases: full encrypted payload/suffix, hash receipt, progress, interrupted sends, bad replies and read failures");
    return 0;
}
