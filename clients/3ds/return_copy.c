#include "return_copy.h"
#include "title_layout.h"
#include <mbedtls/sha256.h>
#include <stdio.h>
#include <string.h>
#include <errno.h>
#include <fcntl.h>
#include <unistd.h>
#include <sys/stat.h>
#include <sys/statvfs.h>
#include <dirent.h>

uint8_t returnFormat(uint64_t title,uint8_t media,uint32_t size){
    if(media)return 0; // Cartridge writes and staging are intentionally unavailable.
    for(unsigned i=0;i<sizeof titles/sizeof *titles;i++)
        if(title==(0x0004000000000000ULL|titles[i].low) && size==titles[i].size)return (uint8_t)(i+1);
    return 0;
}
bool returnValidate(const uint8_t *h,size_t length,uint64_t title,uint8_t media,uint32_t size,
                    const uint8_t baseline[32],const uint8_t *working){
    if(length!=RETURN_HEADER || !returnFormat(title,media,size))return false;
    char id[17];snprintf(id,sizeof id,"%016llX",(unsigned long long)title);
    uint32_t received=(uint32_t)h[38]|(uint32_t)h[39]<<8|(uint32_t)h[40]<<16|(uint32_t)h[41]<<24;
    uint8_t digest[32];
    return !memcmp(h,"DXR1",4) && !memcmp(h+20,id,16) && h[36]==media && h[37]==returnFormat(title,media,size) &&
        received==size && !memcmp(h+42,baseline,32) && !mbedtls_sha256(working,size,digest,0) && !memcmp(h+74,digest,32);
}
static bool directory(const char *path){
    if(!mkdir(path,0700))return true;
    struct stat st;return errno==EEXIST && !stat(path,&st) && S_ISDIR(st.st_mode);
}
static bool verify(const char *path,size_t size,const uint8_t hash[32]){
    FILE *f=fopen(path,"rb");if(!f)return false;
    mbedtls_sha256_context sha;mbedtls_sha256_init(&sha);
    int result=mbedtls_sha256_starts(&sha,0);size_t total=0,n;uint8_t block[4096],digest[32];
    while(!result && (n=fread(block,1,sizeof block,f))>0){total+=n;if(total>size){result=-1;break;}result=mbedtls_sha256_update(&sha,block,n);}
    bool ok=!result && !ferror(f) && total==size && !mbedtls_sha256_finish(&sha,digest) && !memcmp(digest,hash,32);
    mbedtls_sha256_free(&sha);if(fclose(f))ok=false;return ok;
}
static bool durable(const char *path,const uint8_t *data,size_t size,const uint8_t hash[32]){
    int fd=open(path,O_WRONLY|O_CREAT|O_EXCL,0600);
    if(fd<0){
        if(errno!=EEXIST || !verify(path,size,hash))return false;
        // A prior attempt may have written every byte but failed its flush.
        // Retrying must successfully flush too, not just read cached bytes.
        fd=open(path,O_RDWR);if(fd<0)return false;
        bool flushed=fsync(fd)==0;if(close(fd))flushed=false;
        return flushed && verify(path,size,hash);
    }
    size_t at=0;bool ok=true;
    while(at<size){ssize_t n=write(fd,data+at,size-at);if(n<0 && errno==EINTR)continue;if(n<=0){ok=false;break;}at+=(size_t)n;}
    if(fsync(fd))ok=false;
    if(close(fd))ok=false;
    // Failed/partial files remain for inspection, never overwritten or deleted.
    return ok && verify(path,size,hash);
}
bool stageReturn(const char *root,const uint8_t h[RETURN_HEADER],const uint8_t *original,const uint8_t *working,size_t size,char error[192]){
    char id[33],path[256];uint8_t hash[32];
    snprintf(error,192,"SD staging failed. Live game unchanged; keep recovery files.");
    if(size<32768 || size>524288 || strlen(root)>130 || memcmp(h,"DXR1",4) ||
       mbedtls_sha256(original,size,hash,0) || memcmp(hash,h+42,32) ||
       mbedtls_sha256(working,size,hash,0) || memcmp(hash,h+74,32))return false;
    for(unsigned i=0;i<16;i++)snprintf(id+i*2,3,"%02x",h[4+i]);
    if(!directory(root))return false;
    struct statvfs space;
    if(statvfs(root,&space) || (uint64_t)space.f_bavail*space.f_frsize<(uint64_t)size*2+8192){
        snprintf(error,192,"Not enough verified free SD space for two independent copies.");return false;
    }
    const char *dirs[]={"recovery","staged","transactions"};
    for(unsigned i=0;i<3;i++){snprintf(path,sizeof path,"%s/%s",root,dirs[i]);if(!directory(path))return false;}
    snprintf(path,sizeof path,"%s/recovery/%s.original.bin",root,id);
    if(!durable(path,original,size,h+42)){snprintf(error,192,"Recovery backup could not be verified. No live save written; keep SD files.");return false;}
    snprintf(path,sizeof path,"%s/staged/%s.working.bin",root,id);
    if(!durable(path,working,size,h+74)){snprintf(error,192,"Working copy could not be verified. Recovery backup retained; live save unchanged.");return false;}
    snprintf(path,sizeof path,"%s/transactions/%s.dxr",root,id);
    if(mbedtls_sha256(h,RETURN_HEADER,hash,0) || !durable(path,h,RETURN_HEADER,hash)){
        snprintf(error,192,"SD receipt could not be verified. Keep both copies; live save unchanged.");return false;}
    return true;
}


bool returnCapacity(const char *root){
    if(strlen(root)>130)return false;
    const char *dirs[]={"recovery","staged","transactions"};char path[256];
    for(unsigned i=0;i<3;i++){
        snprintf(path,sizeof path,"%s/%s",root,dirs[i]);DIR *d=opendir(path);
        if(!d){if(errno==ENOENT)continue;return false;}
        unsigned count=0,seen=0;bool ok=true;struct dirent *e;errno=0;
        while((e=readdir(d))){
            if(++seen>128){ok=false;break;}
            if(!strcmp(e->d_name,".") || !strcmp(e->d_name,".."))continue;
            size_t n=strlen(e->d_name);
            if(i==2 && n>12 && !strcmp(e->d_name+n-12,".restore.log"))continue;
            if(++count>=8){ok=false;break;}
        }
        if(errno)ok=false;
        if(closedir(d))ok=false;
        if(!ok)return false;
    }
    return true;
}

bool returnVerifyFile(const char *path,size_t size,const uint8_t hash[32]){return verify(path,size,hash);}
bool returnWriteFile(const char *path,const uint8_t *data,size_t size,const uint8_t hash[32]){return durable(path,data,size,hash);}
