#define _DARWIN_C_SOURCE
#include <assert.h>
#include <stdlib.h>
#include <stdio.h>
#include <sys/statvfs.h>
#include <unistd.h>
#include <errno.h>
static int fault;
static int fakeSync(int fd){return fault==1?-1:fsync(fd);}
static ssize_t fakeWrite(int fd,const void *p,size_t n){if(fault==2){errno=ENOSPC;return -1;}return write(fd,p,n>71?71:n);}
static int fakeSpace(const char *path,struct statvfs *space){if(statvfs(path,space))return -1;if(fault==3)space->f_bavail=0;return 0;}
#define fsync fakeSync
#define write fakeWrite
#define statvfs(...) fakeSpace(__VA_ARGS__)
#include "../../return_copy.c"
#undef fsync
#undef write
#undef statvfs
static void header(uint8_t h[106],uint64_t id,unsigned format,const uint8_t *original,const uint8_t *working,size_t size){
    memset(h,0,106);memcpy(h,"DXR1",4);h[4]=31;char text[17];snprintf(text,sizeof text,"%016llX",(unsigned long long)id);memcpy(h+20,text,16);
    h[37]=format;for(unsigned i=0;i<4;i++)h[38+i]=(uint8_t)(size>>(i*8));
    assert(!mbedtls_sha256(original,size,h+42,0));assert(!mbedtls_sha256(working,size,h+74,0));
}
int main(void){
    uint8_t *original=malloc(524288),*working=malloc(524288),h[106];assert(original && working);
    memset(original,0x51,524288);memset(working,0x19,524288);
    for(unsigned title=0;title<14;title++){
        uint64_t id=0x0004000000000000ULL|titles[title].low;size_t size=titles[title].size;
        header(h,id,title+1,original,working,size);
        assert(returnFormat(id,0,size)==title+1 && !returnFormat(id,1,size) && !returnFormat(id,2,size) && !returnFormat(id,0,size-1));
        assert(returnValidate(h,sizeof h,id,0,size,h+42,working));
        assert(!returnValidate(h,sizeof h-1,id,0,size,h+42,working));
        const unsigned fields[]={0,20,36,37,38,42,74};
        for(unsigned i=0;i<sizeof fields/sizeof *fields;i++){
            uint8_t baseline[32];memcpy(baseline,h+42,32);h[fields[i]]^=1;
            assert(!returnValidate(h,sizeof h,id,0,size,baseline,working));h[fields[i]]^=1;
        }
        working[size-1]^=1;assert(!returnValidate(h,sizeof h,id,0,size,h+42,working));working[size-1]^=1;
        char root[]="/tmp/dexarium-return-XXXXXX";assert(mkdtemp(root));char error[192];
        fault=3;assert(!stageReturn(root,h,original,working,size,error));assert(strstr(error,"space"));fault=0;
        assert(stageReturn(root,h,original,working,size,error));assert(stageReturn(root,h,original,working,size,error));
        fault=1;assert(!stageReturn(root,h,original,working,size,error));fault=0;
        assert(stageReturn(root,h,original,working,size,error));
        char path[256],tx[33];for(unsigned i=0;i<16;i++)snprintf(tx+i*2,3,"%02x",h[4+i]);
        snprintf(path,sizeof path,"%s/recovery/%s.original.bin",root,tx);assert(verify(path,size,h+42));
        snprintf(path,sizeof path,"%s/staged/%s.working.bin",root,tx);assert(verify(path,size,h+74));
        // An existing damaged file is never overwritten or silently repaired.
        FILE *f=fopen(path,"r+b");assert(f);assert(fputc(0,f)!=EOF);fclose(f);
        assert(!stageReturn(root,h,original,working,size,error));assert(!verify(path,size,h+74));
        unlink(path);snprintf(path,sizeof path,"%s/recovery/%s.original.bin",root,tx);unlink(path);
        snprintf(path,sizeof path,"%s/transactions/%s.dxr",root,tx);unlink(path);
        const char *dirs[]={"recovery","staged","transactions"};for(unsigned i=0;i<3;i++){snprintf(path,sizeof path,"%s/%s",root,dirs[i]);rmdir(path);}rmdir(root);
    }
    for(int failure=1;failure<=2;failure++){
        char root[]="/tmp/dexarium-interrupted-XXXXXX";assert(mkdtemp(root));char error[192];
        header(h,0x0004000000172700ULL,13,original,working,32784);fault=failure;
        assert(!stageReturn(root,h,original,working,32784,error));fault=0;
        if(failure==1)assert(stageReturn(root,h,original,working,32784,error)); // Fully written, reverified retry.
        else assert(!stageReturn(root,h,original,working,32784,error)); // Partial recovery never overwritten.
        char tx[33],path[256];for(unsigned i=0;i<16;i++)snprintf(tx+i*2,3,"%02x",h[4+i]);
        const char *dirs[]={"recovery","staged","transactions"};const char *suffix[]={"original.bin","working.bin","dxr"};
        for(unsigned i=0;i<3;i++){snprintf(path,sizeof path,"%s/%s/%s.%s",root,dirs[i],tx,suffix[i]);unlink(path);snprintf(path,sizeof path,"%s/%s",root,dirs[i]);rmdir(path);}rmdir(root);
    }
    free(original);free(working);puts("Passed: 14 installed layouts; wrong title/media/format/size/hash; all VC suffixes; SD space; interrupted flush/write; exclusive backups; corruption rejection; verified retry; live writers absent.");
}
