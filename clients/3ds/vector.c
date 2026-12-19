// Host interop harness. Synthetic Sun fixture and ephemeral code arrive via stdin.
#include "wire.h"
#include <stdio.h>
#include "manual.h"
static unsigned char data[0x6BE00+17]="0004000000164800";
static int exchange(const char *path,const uint8_t *request,size_t count,uint8_t *reply,size_t length){
    (void)path;
    fwrite(request,1,count,stdout);fflush(stdout);
    return fread(reply,1,length,stdin)==length?200:400;
}
int main(int argc,char **argv){
    (void)argv;
    unsigned char code[16], nonce[12]={0}, upload[12]={1}, tag[16], digest[32],reply[48];
    if(argc>1){
        char pin[7]={0};unsigned char random[32]={42};
        if(fread(pin,1,6,stdin)!=6 || manualKey(pin,random,exchange,code)!=200)return 5;
    }else if(fread(code,1,16,stdin)!=16)return 1;
    if(message(1,code,NULL,nonce,data,0,tag))return 1;
    fwrite(nonce,1,12,stdout); fwrite(tag,1,16,stdout); fflush(stdout);
    if(fread(tag,1,16,stdin)!=16 || message(2,code,NULL,nonce,data,0,tag))return 2;
    if(fread(data+17,1,sizeof data-17,stdin)!=sizeof data-17 ||
       mbedtls_sha256(data+17,sizeof data-17,digest,0) ||
       message(3,code,nonce,upload,data,sizeof data,tag))return 3;
    fwrite(upload,1,12,stdout); fwrite(data,1,sizeof data,stdout); fwrite(tag,1,16,stdout); fflush(stdout);
    if(fread(reply,1,48,stdin)!=48 || message(4,code,nonce,upload,reply,32,reply+32) ||
       memcmp(reply,digest,32))return 4;
    return 0;
}
