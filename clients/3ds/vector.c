// Host interop harness. Synthetic Sun fixture and ephemeral code arrive via stdin.
#include "wire.h"
#include <stdio.h>
#include "manual.h"
#include "title_layout.h"
#include "return_copy.h"
#include "copy_catalog.h"
#include <stdlib.h>
static unsigned char data[524288+17]="0004000000164800";
static int exchange(const char *path,const uint8_t *request,size_t count,uint8_t *reply,size_t length){
    (void)path;
    fwrite(request,1,count,stdout);fflush(stdout);
    return fread(reply,1,length,stdin)==length?200:400;
}
static int returning(const char *title,bool extended){
    uint64_t id=strtoull(title,NULL,16);size_t size=0;
    for(unsigned i=0;i<14;i++)if(id==(0x0004000000000000ULL|titles[i].low))size=titles[i].size;
    if(!size)return 10;
    uint8_t code[16],binding[12]={1},pair[28]={1},dummy=0;
    if(fread(code,1,16,stdin)!=16 || message(1,code,NULL,pair,&dummy,0,pair+12))return 11;
    fwrite(pair,1,sizeof pair,stdout);fflush(stdout);
    uint8_t proof[16];if(fread(proof,1,16,stdin)!=16 || message(2,code,NULL,binding,&dummy,0,proof))return 12;
    size_t headerSize=extended?RECEIVE_HEADER:RETURN_HEADER,wireSize=size+headerSize+28;
    uint8_t *original=malloc(size),*frame=malloc(wireSize),baseline[32],request[82]={2};
    if(!original || !frame)return 13;
    if(fread(original,1,size,stdin)!=size || mbedtls_sha256(original,size,baseline,0))return 14;
    memcpy(request+12,title,16);request[28]=0;request[29]=returnFormat(id,0,size);
    for(unsigned i=0;i<4;i++)request[30+i]=(uint8_t)(size>>(i*8));memcpy(request+34,baseline,32);
    if(message(5,code,binding,request,request+12,54,request+66))return 15;
    fwrite(request,1,sizeof request,stdout);fflush(stdout);
    if(fread(frame,1,wireSize,stdin)!=wireSize ||
       message(6,code,binding,frame,frame+12,size+headerSize,frame+size+headerSize+12) ||
       !returnValidate(frame+12,RETURN_HEADER,id,0,size,baseline,frame+12+headerSize))return 16;
    if(extended && (frame[126]>1 || frame[127]>64 || frame[192]>1 || !copyText(frame+128,frame[127],64)))return 19;
    uint8_t receipt[108]={3};memcpy(receipt+12,frame+16,16);memcpy(receipt+28,frame+86,32);memcpy(receipt+60,baseline,32);
    if(message(7,code,binding,receipt,receipt+12,80,receipt+92))return 17;
    fwrite(receipt,1,sizeof receipt,stdout);fflush(stdout);
    if(fread(proof,1,16,stdin)!=16 || message(8,code,binding,receipt,&dummy,0,proof))return 18;
    free(frame);free(original);return 0;
}
int main(int argc,char **argv){
    if(argc==3 && !strcmp(argv[1],"return"))return returning(argv[2],false);
    if(argc==3 && !strcmp(argv[1],"receive"))return returning(argv[2],true);
    size_t payload=0x6BE00;
    if(argc==3 && !strcmp(argv[1],"vc")){
        unsigned long long id=strtoull(argv[2],NULL,16);bool found=false;
        for(unsigned i=8;i<14;i++)if(id==(0x0004000000000000ULL|titles[i].low)){payload=titles[i].size;found=true;break;}
        if(!found)return 6;
        snprintf((char*)data,17,"%016llX",id);
    }
    size_t length=payload+17;
    unsigned char code[16], nonce[12]={0}, upload[12]={1}, tag[16], digest[32],reply[48];
    if(argc==2 && !strcmp(argv[1],"manual")){
        char pin[7]={0};unsigned char random[32]={42};
        if(fread(pin,1,6,stdin)!=6 || manualKey(pin,random,exchange,code)!=200)return 5;
    }else if(fread(code,1,16,stdin)!=16)return 1;
    if(message(1,code,NULL,nonce,data,0,tag))return 1;
    fwrite(nonce,1,12,stdout); fwrite(tag,1,16,stdout); fflush(stdout);
    if(fread(tag,1,16,stdin)!=16 || message(2,code,NULL,nonce,data,0,tag))return 2;
    if(fread(data+17,1,payload,stdin)!=payload ||
       mbedtls_sha256(data+17,payload,digest,0) ||
       message(3,code,nonce,upload,data,length,tag))return 3;
    fwrite(upload,1,12,stdout); fwrite(data,1,length,stdout); fwrite(tag,1,16,stdout); fflush(stdout);
    if(fread(reply,1,48,stdin)!=48 || message(4,code,nonce,upload,reply,32,reply+32) ||
       memcmp(reply,digest,32))return 4;
    return 0;
}
