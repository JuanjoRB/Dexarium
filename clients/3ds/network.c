#include "network.h"
#include "lifecycle.h"
#include "wire.h"
#include "manual.h"
#include "return_copy.h"
#include "copy_catalog.h"
#include <sys/stat.h>
#include <arpa/inet.h>
#include <errno.h>
#include <fcntl.h>
#include <poll.h>
#include <stdio.h>
#include <stdlib.h>
#include <unistd.h>

char address[24];
bool paired;
static struct sockaddr_in desktop;
static u8 key[16],binding[12];
static char receivedId[33];
const char *receivedCopyId(void){return receivedId;}

void forget(void){
    mbedtls_platform_zeroize(key,sizeof key);
    paired=false;
    address[0]=0;
}
void networkSuspend(void){
    // Software-keyboard applets also suspend the application. Preserve an
    // unfinished pairing address until its keyboard returns.
    if(paired)forget();
}
static bool networkContinue(unsigned epoch){
    return aptMainLoop() && !aptShouldClose() && epoch==linkInterruption();
}
static bool waitFor(int fd,short event,int ms){
    struct pollfd p={fd,event,0};
    return poll(&p,1,ms)>0 && (p.revents&event);
}
static bool lan(struct in_addr ip){
    u32 n=ntohl(ip.s_addr);
    return (n>>24)==10 || (n>>16)==0xc0a8 || (n>>20)==0xac1;
}
static bool keyboard(const char *hint,char *buf,int len){
    SwkbdState state;
    swkbdInit(&state,len==6?SWKBD_TYPE_NUMPAD:SWKBD_TYPE_NORMAL,2,len);
    if(len==6)swkbdSetPasswordMode(&state,SWKBD_PASSWORD_HIDE_DELAY);
    swkbdSetHintText(&state,hint);
    return swkbdInputText(&state,buf,len+1)==SWKBD_BUTTON_CONFIRM;
}
static bool endpoint(struct in_addr ip,const char *port){
    char *end;
    long n=strtol(port,&end,10);
    if(!lan(ip) || *end || n<1024 || n>65535)return false;
    desktop=(struct sockaddr_in){.sin_family=AF_INET,.sin_port=htons(n),.sin_addr=ip};
    snprintf(address,sizeof address,"%s:%ld",inet_ntoa(ip),n);
    return true;
}
static bool discover(void){
    int fd=socket(AF_INET,SOCK_DGRAM,0);
    if(fd<0)return false;
    struct sockaddr_in addr={.sin_family=AF_INET,.sin_port=htons(35816)};
    bool found=false;
    unsigned epoch=linkInterruption();
    if(!bind(fd,(struct sockaddr*)&addr,sizeof addr)){
        int enabled=1;
        setsockopt(fd,SOL_SOCKET,SO_BROADCAST,&enabled,sizeof enabled);
        struct sockaddr_in probe={.sin_family=AF_INET,.sin_port=htons(35817),.sin_addr={.s_addr=INADDR_BROADCAST}};
        const char query[]="DX3/1 DISCOVER";
        u64 start=osGetTime();
        while(osGetTime()-start<6500 && networkContinue(epoch)){
            sendto(fd,query,sizeof query-1,0,(struct sockaddr*)&probe,sizeof probe);
            if(!waitFor(fd,POLLIN,900))continue;
            char msg[32]={0};
            socklen_t len=sizeof addr;
            int n=recvfrom(fd,msg,31,0,(struct sockaddr*)&addr,&len);
            if((n==10 || n==11) && !memcmp(msg,"DX3/1 ",6) && endpoint(addr.sin_addr,msg+6)){
                found=true;break;
            }
        }
    }
    close(fd);
    return found;
}
static bool transmit(int fd,const u8 *p,size_t n,u64 start,unsigned epoch,bool report){
    size_t total=n;
    u64 painted=0;
    while(n && osGetTime()-start<40000 && networkContinue(epoch)){
        if(!waitFor(fd,POLLOUT,500))continue;
        int sent=send(fd,p,n>8192?8192:n,0);
        if(sent<0 && (errno==EWOULDBLOCK || errno==EAGAIN || errno==EINTR))continue;
        if(sent<=0)return false;
        p+=sent;n-=sent;
        if(report && (n==0 || osGetTime()-painted>=100)){
            sendProgress("Sending encrypted copy",total-n,total);
            painted=osGetTime();
        }
    }
    return n==0;
}
static int post(const char *path,const u8 *data,size_t size,u8 *reply,size_t expected){
    int fd=socket(AF_INET,SOCK_STREAM,0);
    if(fd<0)return 0;
    int result=0;
    unsigned epoch=linkInterruption();
    u64 start=osGetTime();
    char buf[1024];
    int n=snprintf(buf,sizeof buf,"POST /link/%s HTTP/1.1\r\nHost: %s\r\nContent-Length: %u\r\nConnection: close\r\n\r\n",
        path,address,(unsigned)size);
    if(fcntl(fd,F_SETFL,O_NONBLOCK)<0)goto done;
    if(connect(fd,(struct sockaddr*)&desktop,sizeof desktop)<0 && errno!=EINPROGRESS && errno!=EWOULDBLOCK)goto done;
    if(!transmit(fd,(u8*)buf,n,start,epoch,false) || !transmit(fd,data,size,start,epoch,strcmp(path,"save")==0))goto done;
    if(!strcmp(path,"save"))sendProgress("Waiting for Desktop verification",size,size);
    size_t used=0,received=0;bool headers=false;
    while(osGetTime()-start<45000 && networkContinue(epoch)){
        if(!waitFor(fd,POLLIN,500))continue;
        int got=recv(fd,headers?(void*)(reply+received):(void*)(buf+used),
            headers?expected-received:sizeof buf-1-used,0);
        if(got<0 && (errno==EWOULDBLOCK || errno==EAGAIN || errno==EINTR))continue;
        if(got<=0)break;
        if(headers)received+=(size_t)got;
        else{
            used+=(size_t)got;buf[used]=0;
            char *body=strstr(buf,"\r\n\r\n");
            if(!body){if(used==sizeof buf-1)break;continue;}
            if(strncmp(buf,"HTTP/1.1 ",9))break;
            int status=atoi(buf+9);
            if(status!=200){result=status;break;}
            // Kestrel supplies a bounded Content-Length for every binary reply.
            char *length=strstr(buf,"Content-Length:");
            if(!length || length>body)break;
            char *end;unsigned long declared=strtoul(length+15,&end,10);
            if(end==length+15 || strncmp(end,"\r\n",2) || declared!=expected)break;
            received=used-(size_t)(body+4-buf);
            if(received>expected)break;
            memcpy(reply,body+4,received);headers=true;
        }
        if(received==expected){result=200;break;}
        if(!strcmp(path,"return") || !strcmp(path,"receive"))sendProgress("Receiving working copy",received,expected);
    }
done:
    if(epoch!=linkInterruption() || aptShouldClose())result=-2;
    close(fd);
    return result;
}
static const char *failure(int status){
    switch(status){
        case -2:return "Connection interrupted. Pair again.";
        case 403:return "Check pairing code or start again.";
        case 409:return "Busy or received. Check Desktop.";
        case 413:return "Raise Desktop's upload limit.";
        case 400:return "Save rejected. Check Desktop.";
        case 404:return "Select 3DS mode on Desktop.";
        default:return "No reply. Check Wi-Fi and Devices.";
    }
}
const char *scanPairing(char payload[80]);
const char *pairDesktop(int mode){
    forget();
    char text[33]={0};
    if(mode==0){
        char payload[80]={0};
        const char *error=scanPairing(payload);
        if(error)return error;
        char *host=payload+4,*port=strchr(host,'|');
        char *secret=port?strchr(port+1,'|'):NULL;
        struct in_addr ip;
        if(!secret || strlen(secret+1)!=32)return "Invalid pairing QR";
        *port++=0; *secret++=0;
        if(!inet_aton(host,&ip) || !endpoint(ip,port))return "Invalid desktop address";
        memcpy(text,secret,33);
        mbedtls_platform_zeroize(payload,sizeof payload);
    }else if(mode==2){
        struct in_addr ip;
        if(!keyboard("Desktop IP:port",text,21))return "Cancelled";
        char *port=strchr(text,':');
        if(!port)return "Use IP:port, e.g. 192.168.1.2:8000";
        *port++=0;
        if(!inet_aton(text,&ip) || !endpoint(ip,port))return "Use a private IPv4 and port.";
    }else if(!discover())return "Not found. Press Y for IP:port.";
    char hint[64];
    snprintf(hint,sizeof hint,"%s  Six-digit pairing code",address);
    if(mode!=0){
        if(!keyboard(hint,text,6))return "Cancelled";
        if(strlen(text)!=6 || strspn(text,"0123456789")!=6)return "Enter all six digits.";
        u8 random[32];
        if(R_FAILED(PS_GenerateRandomBytes(random,sizeof random)))return "Random service unavailable.";
        int result=manualKey(text,random,post,key);
        mbedtls_platform_zeroize(random,sizeof random);
        mbedtls_platform_zeroize(text,sizeof text);
        if(result!=200)return failure(result);
    }else{
    bool valid=strlen(text)==32;
    for(int i=0;valid && i<32;i++){
        char c=text[i];
        int v=c>='0' && c<='9'?c-'0':c>='a' && c<='f'?10+c-'a':c>='A' && c<='F'?10+c-'A':-1;
        if(v<0)valid=false;
        else key[i/2]=(key[i/2]<<4)|v;
    }
    mbedtls_platform_zeroize(text,sizeof text);
    if(!valid){forget();return "Use 32 letters A-F or digits.";}
    }
    const char *route=mode?"confirm":"pair";
    u8 request[28],proof[16],dummy=0;
    if(R_FAILED(PS_GenerateRandomBytes(request,12)) || message(1,key,NULL,request,&dummy,0,request+12)){
        forget();return "Pairing security unavailable.";
    }
    int status=post(route,request,sizeof request,proof,16);
    if(!status)status=post(route,request,sizeof request,proof,16);
    if(status!=200 || message(2,key,NULL,request,&dummy,0,proof)){
        forget();return status==200?"Desktop proof failed.":failure(status);
    }
    memcpy(binding,request,12);
    paired=true;
    return "Paired. Choose a game and press A.";
}
const char *sendGame(Game g,bool *verified){
    *verified=false;
    sendProgress("Reading save",0,0);
    if(!paired)return "Pair first.";
    size_t size=g.size+45;
    u8 *frame=malloc(size);
    if(!frame)return "Not enough memory.";
    u8 digest[32],reply[48];
    const char *result;
    snprintf((char*)frame+12,17,"%016llX",(unsigned long long)g.id);
    frame[28]=g.media;
    if(readGame(g,frame+29)){
        sendProgress("Encrypting copy",0,0);
        result="Encryption failed. Nothing sent.";
        if(R_SUCCEEDED(PS_GenerateRandomBytes(frame,12)) && !mbedtls_sha256(frame+29,g.size,digest,0) &&
           !message(3,key,binding,frame,frame+12,g.size+17,frame+29+g.size)){
            sendProgress("Sending encrypted copy",0,size);
            int status=post("save",frame,size,reply,48);
            if(!status)status=post("save",frame,size,reply,48);
            if(status!=200)result=failure(status);
            else if(message(4,key,binding,frame,reply,32,reply+32) || memcmp(digest,reply,32))
                result="Unverified. Check Desktop first.";
            else{*verified=true;result="Verified! Review on Desktop.";}
            forget();
        }
    }else result=gameReadError();
    mbedtls_platform_zeroize(frame,size);
    free(frame);
    return result;
}


const char *receiveReturn(Game g,bool *verified){
    *verified=false;receivedId[0]=0;
    if(!paired)return "Pair first.";
    u8 format=returnFormat(g.id,g.media,g.size);
    if(!format)return "SD staging supports known installed titles only. Game cards are blocked.";
    size_t length=g.size+RECEIVE_OVERHEAD;
    u8 *frame=malloc(length),*original=malloc(g.size);
    if(!frame || !original){free(frame);free(original);return "Not enough memory for two safe copies.";}
    static char error[192];const char *result=error;
    snprintf(error,sizeof error,"Return failed. Live game unchanged.");
    u8 request[82],baseline[32];
    sendProgress("Checking current game save",0,0);
    if(!readGame(g,original)){result=gameReadError();goto doneReturn;}
    if(mbedtls_sha256(original,g.size,baseline,0) || R_FAILED(PS_GenerateRandomBytes(request,12)))goto doneReturn;
    snprintf((char*)request+12,17,"%016llX",(unsigned long long)g.id);
    request[28]=0;request[29]=format;
    for(unsigned i=0;i<4;i++)request[30+i]=(u8)(g.size>>(i*8));
    memcpy(request+34,baseline,32);
    if(message(5,key,binding,request,request+12,54,request+66))goto doneReturn;
    sendProgress("Requesting working copy",0,0);
    int status=post("receive",request,sizeof request,frame,length);
    if(!status)status=post("receive",request,sizeof request,frame,length);
    if(status!=200){result=status==409?"The selected game or its current progress does not match. Check Desktop. Your game is unchanged.":status==404?"Update Dexarium Desktop to receive saves. Your game is unchanged.":failure(status);goto doneReturn;}
    if(message(6,key,binding,frame,frame+12,g.size+RECEIVE_HEADER,frame+12+g.size+RECEIVE_HEADER) ||
       !returnValidate(frame+12,RETURN_HEADER,g.id,g.media,g.size,baseline,frame+12+RECEIVE_HEADER)){
        result="Return authentication, title, size or fingerprint failed. No files staged.";goto doneReturn;
    }
    // Re-read immediately before staging; never back up a stale in-memory save.
    sendProgress("Checking for game changes",0,0);
    u8 reread[32];
    if(!readGame(g,original) || mbedtls_sha256(original,g.size,reread,0) || memcmp(reread,baseline,32)){
        result="Game changed during transfer. Import its current save again.";goto doneReturn;
    }
    sendProgress("Verifying SD recovery and copy",0,0);
    mkdir("sdmc:/3ds",0700);
    bool duplicate=false;
    if(!copyStage("sdmc:/3ds/DexariumLink",frame+12,original,frame+12+RECEIVE_HEADER,g.size,error,&duplicate))goto doneReturn;
    u8 receipt[108],ack[16];
    if(R_FAILED(PS_GenerateRandomBytes(receipt,12)))goto doneReturn;
    memcpy(receipt+12,frame+16,16);memcpy(receipt+28,frame+86,32);memcpy(receipt+60,baseline,32);
    if(message(7,key,binding,receipt,receipt+12,80,receipt+92))goto doneReturn;
    status=post("staged",receipt,sizeof receipt,ack,sizeof ack);
    if(!status)status=post("staged",receipt,sizeof receipt,ack,sizeof ack);
    if(status!=200 || message(8,key,binding,receipt,ack,0,ack)){
        result="Copies verified on SD, but Desktop acknowledgement failed. Keep files; live save unchanged.";goto doneReturn;
    }
    for(unsigned i=0;i<16;i++)snprintf(receivedId+i*2,3,"%02x",frame[16+i]);
    *verified=true;result=duplicate?"Already saved here. Verified files reused; your game stays unchanged.":"Save received safely. A recovery copy is protected. Your game stays unchanged.";
doneReturn:
    mbedtls_platform_zeroize(original,g.size);mbedtls_platform_zeroize(frame,length);
    free(original);free(frame);forget();return result;
}
