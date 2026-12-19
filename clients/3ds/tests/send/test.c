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

static u8 wire[32768+45],response[200];
static size_t accumulated,responseSize;
static unsigned epoch;
static bool header,interrupt,corrupt;
static int notifications,closed;
static size_t last,totalSeen;
unsigned linkInterruption(void){return epoch;}
bool aptMainLoop(void){return true;}
bool aptShouldClose(void){return false;}
u64 osGetTime(void){static u64 time;time+=101;return time;}
int PS_GenerateRandomBytes(void *buffer,size_t size){memset(buffer,7,size);return 0;}
bool readGame(Game game,u8 *buffer){memset(buffer,0x55,game.size);return true;}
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
    if(!header){header=true;return size;}
    size_t part=size>4096?4096:size;
    assert(accumulated+part<=sizeof wire);
    memcpy(wire+accumulated,data,part);accumulated+=part;
    if(interrupt)epoch++;
    return part;
}
ssize_t testRecv(int fd,void *data,size_t size,int flags){
    (void)fd;(void)flags;assert(accumulated==sizeof wire);
    if(!responseSize){
        u8 input[17]={4},derived[32],digest[32],original[32768];
        memcpy(input+1,key,16);
        mbedtls_sha256(input,sizeof input,derived,0);
        memset(original,0x55,sizeof original);mbedtls_sha256(original,sizeof original,digest,0);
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
    Game game={.id=1,.size=32768};
    for(int mode=0;mode<3;mode++){
        accumulated=responseSize=last=totalSeen=0;epoch=0;header=false;
        interrupt=mode==1;corrupt=mode==2;notifications=closed=0;paired=true;
        bool verified=true;
        const char *result=sendGame(game,&verified);
        assert(verified==(mode==0));
        assert(closed==1 && notifications>=3 && !paired);
        if(mode==0)assert(last==sizeof wire && totalSeen==sizeof wire && strstr(result,"Verified"));
        if(mode==1)assert(accumulated==4096 && strstr(result,"interrupted"));
        if(mode==2)assert(strstr(result,"Unverified"));
    }
    puts("Passed short-write progress, interruption and authenticated success/failure checks");
}
