#define _DARWIN_C_SOURCE
#include <dirent.h>
#define main uploadTestCases
#include "../send/test.c"
#undef main
static u8 requestBody[108],nativeReply[33500],live[32784],working[32784],metadata[RECEIVE_HEADER];
static size_t requestCount,replyCount,replyAt;
static int operation,mode,reads;
static int serverMessage(u8 role,const u8 nonce[12],u8 *data,size_t size,u8 tag[16]){
    u8 input[17]={role},derived[32];memcpy(input+1,key,16);assert(!mbedtls_sha256(input,sizeof input,derived,0));
    mbedtls_chachapoly_context cipher;mbedtls_chachapoly_init(&cipher);assert(!mbedtls_chachapoly_setkey(&cipher,derived));
    int result=(role&1)?mbedtls_chachapoly_auth_decrypt(&cipher,size,nonce,binding,12,tag,data,data):
        mbedtls_chachapoly_encrypt_and_tag(&cipher,size,nonce,binding,12,data,data,tag);
    mbedtls_chachapoly_free(&cipher);return result;
}
static ssize_t returningSend(const void *data,size_t size){
    if(size>5 && !memcmp(data,"POST ",5)){
        operation=strstr(data,"/link/staged")?2:1;requestCount=replyCount=replyAt=0;last=0;return size;
    }
    assert(requestCount+size<=sizeof requestBody);memcpy(requestBody+requestCount,data,size);requestCount+=size;return size;
}
static ssize_t returningReply(void *out,size_t capacity){
    if(!replyCount){
        size_t size=operation==1?32784+RECEIVE_OVERHEAD:16;
        assert(requestCount==(operation==1?82:108));
        assert(!serverMessage(operation==1?5:7,requestBody,requestBody+12,requestCount-28,requestBody+requestCount-16));
        char head[80];int n=snprintf(head,sizeof head,"HTTP/1.1 200 OK\r\nContent-Length: %u\r\n\r\n",(unsigned)size);
        memcpy(nativeReply,head,n);replyCount=n+size;u8 *frame=nativeReply+n;
        if(operation==1){
            memset(metadata,0,sizeof metadata);memcpy(metadata,"DXR1",4);metadata[4]=31;
            memcpy(metadata+20,requestBody+12,16);metadata[37]=13;metadata[38]=16;metadata[39]=128;
            assert(!mbedtls_sha256(live,sizeof live,metadata+42,0));assert(!mbedtls_sha256(working,sizeof working,metadata+74,0));
            if(mode==6)metadata[37]=12; // Wrong exact title format despite successful authentication.
            metadata[106]=0;metadata[114]=1;metadata[115]=2;memcpy(metadata+116,"JO",2);metadata[180]=1;
            memset(frame,11,12);memcpy(frame+12,metadata,sizeof metadata);memcpy(frame+12+sizeof metadata,working,sizeof working);
            assert(!serverMessage(6,frame,frame+12,32784+RECEIVE_HEADER,frame+32784+RECEIVE_HEADER+12));
            if(mode==1)frame[size-1]^=1;
            if(mode==2)replyCount-=31; // Connection closes before authenticated payload is complete.
        }else{
            assert(!memcmp(requestBody+12,metadata+4,16));assert(!memcmp(requestBody+28,metadata+74,32));assert(!memcmp(requestBody+60,metadata+42,32));
            u8 dummy=0;assert(!serverMessage(8,requestBody,&dummy,0,frame));if(mode==3)frame[0]^=1;
        }
    }
    if(replyAt==replyCount)return 0;
    size_t n=replyCount-replyAt;if(n>capacity)n=capacity;if(n>509)n=509;
    memcpy(out,nativeReply+replyAt,n);replyAt+=n;return n;
}
static bool returningRead(Game game,u8 *out){
    assert(game.size==sizeof live);reads++;memcpy(out,live,sizeof live);
    if(mode==4 && reads==2)out[0]^=1;
    return mode!=5;
}
static void cleanFiles(const char *root){
    const char *dirs[]={"recovery","staged","transactions","payloads"};char path[256];
    for(unsigned i=0;i<4;i++){
        snprintf(path,sizeof path,"%s/%s",root,dirs[i]);DIR *d=opendir(path);if(!d)continue;struct dirent *e;
        while((e=readdir(d)))if(strcmp(e->d_name,".") && strcmp(e->d_name,"..")){char f[512];snprintf(f,sizeof f,"%s/%s",path,e->d_name);unlink(f);}
        closedir(d);rmdir(path);
    }
    rmdir(root);rmdir("sdmc:/3ds");rmdir("sdmc:");
}
int main(void){
    char previous[1024];assert(getcwd(previous,sizeof previous));sendHook=returningSend;receiveHook=returningReply;readHook=returningRead;
    memset(live,0x55,sizeof live);memset(working,0x6A,sizeof working);for(unsigned i=32768;i<sizeof live;i++){live[i]=(u8)(i-32768);working[i]=live[i];}
    Game game={.id=0x0004000000172700ULL,.size=32784,.filename="/sav.dat"};
    for(mode=0;mode<7;mode++){
        char folder[]="/tmp/dexarium-return-network-XXXXXX";assert(mkdtemp(folder));assert(!chdir(folder));assert(!mkdir("sdmc:",0700));
        paired=true;reads=0;last=totalSeen=0;bool verified=false;
        const char *result=receiveReturn(game,&verified);assert(!paired);assert(verified==(mode==0));
        const char *root="sdmc:/3ds/DexariumLink";char path[256];
        snprintf(path,sizeof path,"%s/transactions/1f000000000000000000000000000000.dxr",root);
        assert((access(path,F_OK)==0)==(mode==0 || mode==3));
        if(mode==0)assert(strstr(result,"game stays unchanged"));
        if(mode==1)assert(strstr(result,"authentication"));
        if(mode==2)assert(strstr(result,"No reply"));
        if(mode==3)assert(strstr(result,"acknowledgement failed"));
        if(mode==4)assert(strstr(result,"changed during transfer"));
        if(mode==5)assert(strstr(result,"Short read"));
        if(mode==6)assert(strstr(result,"title"));
        cleanFiles(root);assert(!chdir(previous));assert(!rmdir(folder));
    }
    puts("Passed receiveReturn end-to-end host flow: encrypted SD staging, exact Gen II suffix, recovery, bad tag, truncated/disconnected reply, failed receipt, changed live save, short read and wrong format. No active-save writes.");
}
