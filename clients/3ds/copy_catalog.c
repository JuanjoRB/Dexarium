#include "copy_catalog.h"
#include "title_layout.h"
#include <mbedtls/sha256.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <time.h>
#include <dirent.h>
#include <errno.h>
#include <sys/stat.h>
#include <sys/statvfs.h>
#include <unistd.h>
static bool idValid(const char *id){return id && strlen(id)==32 && strspn(id,"0123456789abcdef")==32;}
static bool rootValid(const char *root){return root && strlen(root)<=130;}
static void pathFor(char path[256],const char *root,const char *dir,const char *id,const char *ext){snprintf(path,256,"%s/%s/%s.%s",root,dir,id,ext);}
static bool exact(const char *path,uint8_t *data,size_t size){FILE *f=fopen(path,"rb");if(!f)return false;bool ok=fread(data,1,size,f)==size && fgetc(f)==EOF && !ferror(f);if(fclose(f))ok=false;return ok;}
static bool persist(const char *path,const uint8_t *bytes,size_t size){uint8_t hash[32];return !mbedtls_sha256(bytes,size,hash,0) && returnWriteFile(path,bytes,size,hash);}
static void hex(char *out,const uint8_t *bytes,size_t length){for(size_t i=0;i<length;i++)snprintf(out+i*2,3,"%02x",bytes[i]);}
static uint64_t read64(const uint8_t *p){uint64_t n=0;for(unsigned i=0;i<8;i++)n|=(uint64_t)p[i]<<(i*8);return n;}
bool copyText(const uint8_t *s,size_t n,size_t max){
    if(n>max)return false;
    for(size_t at=0;at<n;){
        uint32_t cp=s[at++];unsigned rest=0;uint32_t minimum=0;
        if(cp>=0xC2 && cp<=0xDF){rest=1;cp&=31;minimum=0x80;}
        else if(cp>=0xE0 && cp<=0xEF){rest=2;cp&=15;minimum=0x800;}
        else if(cp>=0xF0 && cp<=0xF4){rest=3;cp&=7;minimum=0x10000;}
        else if(cp>=0x80)return false;
        if(at+rest>n)return false;
        while(rest--){uint8_t c=s[at++];if((c&0xC0)!=0x80)return false;cp=(cp<<6)|(c&63);}
        if(cp<minimum || cp<32 || (cp>=127 && cp<=159) || cp>0x10FFFF || (cp>=0xD800 && cp<=0xDFFF) ||
           (cp>=0x200B && cp<=0x200F) || cp==0x061C || cp==0x00AD || (cp>=0x2028 && cp<=0x202E) || (cp>=0x2060 && cp<=0x206F) || cp==0xFEFF)return false;
    }
    return true;
}
static bool header(SavedCopy *c){
    const uint8_t *h=c->header;char actual[33];hex(actual,h+4,16);
    if(strcmp(c->id,actual) || memcmp(h,"DXR1",4) || h[36])return false;
    c->title=0;for(unsigned i=20;i<36;i++){char a=h[i];unsigned v=a>='0' && a<='9'?a-'0':a>='A' && a<='F'?a-'A'+10:16;if(v>15)return false;c->title=(c->title<<4)|v;}
    c->size=(uint32_t)h[38]|(uint32_t)h[39]<<8|(uint32_t)h[40]<<16|(uint32_t)h[41]<<24;
    if(!returnFormat(c->title,0,c->size) || returnFormat(c->title,0,c->size)!=h[37])return false;
    for(unsigned i=0;i<sizeof titles/sizeof *titles;i++)if(c->title==(0x0004000000000000ULL|titles[i].low)){snprintf(c->game,sizeof c->game,"%s",titles[i].name);return true;}
    return false;
}
static bool fileLocation(char path[256],const char *root,const char *id,const uint8_t *h,bool recovery,size_t size){
    const uint8_t *hash=h+(recovery?42:74);pathFor(path,root,recovery?"recovery":"staged",id,recovery?"original.bin":"working.bin");
    if(returnVerifyFile(path,size,hash))return true;
    // Existing mismatched files are not silently replaced by a different copy.
    struct stat st;if(!stat(path,&st))return false;
    char digest[65];hex(digest,hash,32);pathFor(path,root,recovery?"recovery":"payloads",digest,recovery?"original.bin":"bin");return returnVerifyFile(path,size,hash);
}
bool copyRead(const char *root,const char *id,const uint8_t h[RETURN_HEADER],bool recovery,uint8_t *out,size_t size){
    char path[256];if(!rootValid(root) || !idValid(id) || size<32768 || size>524288 || !fileLocation(path,root,id,h,recovery,size))return false;
    if(!recovery){char deleted[256];pathFor(deleted,root,"transactions",id,"deleted");struct stat st;if(!stat(deleted,&st))return false;}
    if(!exact(path,out,size))return false;
    uint8_t digest[32];return !mbedtls_sha256(out,size,digest,0) && !memcmp(digest,h+(recovery?42:74),32);
}
static void inspect(const char *root,SavedCopy *c){
    char path[256];uint8_t digest[32];mbedtls_sha256(c->header,RETURN_HEADER,digest,0);
    c->working=fileLocation(path,root,c->id,c->header,false,c->size);c->recovery=fileLocation(path,root,c->id,c->header,true,c->size);
    uint8_t info[COPY_INFO],infoHash[32];pathFor(path,root,"transactions",c->id,"info");
    struct stat st;
    if(!stat(path,&st)){
        if(exact(path,info,sizeof info) && !mbedtls_sha256(info,160,infoHash,0) && !memcmp(infoHash,info+160,32) && !memcmp(info,"DXI1",4) && !memcmp(info+128,digest,32) && info[12]<=1 && info[13]<=64 && info[78]<=1 && copyText(info+14,info[13],64)){
            uint64_t utc=read64(info+4);
            if(utc==0 || (utc>=946684800ULL && utc<=4133980800ULL)){
                c->received=utc;c->originKnown=info[12];c->hasInfo=true;c->fromDesktop=info[78]==1;memcpy(c->trainer,info+14,info[13]);c->trainer[info[13]]=0;
            }else c->uncertain=true;
        }else c->uncertain=true;
    }
    uint8_t label[104],labelHash[32];pathFor(path,root,"transactions",c->id,"label");
    if(!stat(path,&st)){
        if(exact(path,label,sizeof label) && !mbedtls_sha256(label,72,labelHash,0) && !memcmp(labelHash,label+72,32) && !memcmp(label,"DXL1",4) && label[4]>0 && label[4]<=32 && copyText(label+5,label[4],32) && !memcmp(label+40,digest,32)){
            c->kept=true;memcpy(c->name,label+5,label[4]);c->name[label[4]]=0;
        }else c->uncertain=true;
    }
    uint8_t tomb[36];pathFor(path,root,"transactions",c->id,"deleted");
    if(!stat(path,&st)){if(exact(path,tomb,36) && !memcmp(tomb,"DXD1",4) && !memcmp(tomb+4,digest,32))c->removed=true;else c->uncertain=true;}
    pathFor(path,root,"transactions",c->id,"restore.log");FILE *f=fopen(path,"rb");
    if(f){uint8_t record[72];size_t n;unsigned records=0;int last=0,mode=0;uint8_t observed[32]={0};
        while((n=fread(record,1,72,f))){
            if(n!=72 || ++records>16 || memcmp(record,"DXJ2",4) || record[4]>1 || record[5]<1 || record[5]>4 || record[6] || record[7] || memcmp(record+8,digest,32)){c->uncertain=true;break;}
            if(record[5]!=1 && (last!=1 || mode!=record[4] || memcmp(observed,record+40,32))){c->uncertain=true;break;}
            if(record[5]==1){if(last==1)c->uncertain=true;memcpy(observed,record+40,32);}
            last=record[5];mode=record[4];
        }
        if(ferror(f))c->uncertain=true;
        if(fclose(f))c->uncertain=true;
        if(last==1 || last==3)c->uncertain=true;
        c->restored=last==2 && mode==0;c->recovered=last==2 && mode==1;
    }
}
int copyList(const char *root,SavedCopy out[COPY_LIMIT]){
    if(!rootValid(root))return -1;
    char path[256];snprintf(path,sizeof path,"%s/transactions",root);DIR *d=opendir(path);
    if(!d)return errno==ENOENT?0:-1;
    struct dirent *e;int count=0;unsigned seen=0;errno=0;
    while((errno=0,(e=readdir(d)))){
        if(++seen>2048){count=-1;break;}
        if(strlen(e->d_name)!=36 || strcmp(e->d_name+32,".dxr"))continue;
        if(count==COPY_LIMIT){count=-1;break;}
        SavedCopy *c=&out[count];memset(c,0,sizeof *c);memcpy(c->id,e->d_name,32);
        if(!idValid(c->id))continue;
        pathFor(path,root,"transactions",c->id,"dxr");c->valid=exact(path,c->header,RETURN_HEADER) && header(c);
        if(c->valid)inspect(root,c);else{strcpy(c->game,"Needs review");c->uncertain=true;}
        count++;
    }
    if(errno && count>=0)count=-1;
    if(closedir(d))count=-1;
    if(count>1)for(int i=0;i<count;i++)for(int j=i+1;j<count;j++)if(out[i].title>out[j].title ||
        (out[i].title==out[j].title && (out[i].received<out[j].received || (out[i].received==out[j].received && strcmp(out[i].id,out[j].id)>0)))){
        SavedCopy temp=out[i];out[i]=out[j];out[j]=temp;
    }
    return count;
}
const char *copyStatus(const SavedCopy *c){return !c->valid || c->uncertain || !c->recovery?"Needs attention":c->removed?(c->kept?"Recovery backup kept":"Recovery backup only"):c->restored?"Restore recorded":c->recovered?"Recovery recorded":c->kept?(c->working?"Kept for later":"Recovery backup kept"):c->working?"Received · restore unavailable":"Recovery backup only";}
bool copyDate(uint64_t utc,char *out,size_t size){
    if(!utc || utc<946684800ULL || utc>4133980800ULL){snprintf(out,size,"Date unavailable");return false;}
    time_t t=(time_t)utc;if((uint64_t)t!=utc){snprintf(out,size,"Date unavailable");return false;}struct tm *local=localtime(&t);if(!local || !strftime(out,size,"%Y-%m-%d  %H:%M",local)){snprintf(out,size,"Date unavailable");return false;}return true;
}
static bool freshCopy(const char *root,const SavedCopy *old,SavedCopy *now){
    if(!rootValid(root) || !idValid(old->id))return false;
    memset(now,0,sizeof *now);memcpy(now->id,old->id,33);char path[256];pathFor(path,root,"transactions",old->id,"dxr");
    if(!exact(path,now->header,RETURN_HEADER) || memcmp(now->header,old->header,RETURN_HEADER) || !header(now))return false;
    now->valid=true;inspect(root,now);return true;
}
bool copyKeep(const char *root,const SavedCopy *copy,const char *name,bool confirmed){
    SavedCopy now;
    if(!confirmed || !copy || !name || !freshCopy(root,copy,&now) || (!now.working && !now.recovery) || now.uncertain ||
       !copyText((const uint8_t*)name,strlen(name),32) || !*name)return false;
    char path[256];uint8_t label[104]={0};memcpy(label,"DXL1",4);label[4]=(uint8_t)strlen(name);memcpy(label+5,name,label[4]);mbedtls_sha256(now.header,RETURN_HEADER,label+40,0);mbedtls_sha256(label,72,label+72,0);
    pathFor(path,root,"transactions",now.id,"label");
    if(!now.kept || !strcmp(name,now.name))return persist(path,label,sizeof label);
    // Only explicitly confirmed display-name changes replace metadata. All save
    // payloads, original labels on failure, and recovery/history stay protected.
    char next[256];pathFor(next,root,"transactions",now.id,"label.next");
    if(!persist(next,label,sizeof label))return false;
    return rename(next,path)==0;
}
bool copyDelete(const char *root,const SavedCopy *copy,bool confirmed){
    SavedCopy now;if(!confirmed || !copy || !freshCopy(root,copy,&now) || now.uncertain || !now.recovery)return false;
    if(now.removed)return true;
    if(!now.working)return false;
    SavedCopy *all=calloc(COPY_LIMIT,sizeof *all);if(!all)return false;
    int count=copyList(root,all);if(count<0){free(all);return false;}
    bool shared=false;
    for(int i=0;i<count;i++){
        if(!all[i].valid){shared=true;break;}
        if(strcmp(all[i].id,now.id) && (!all[i].removed || all[i].uncertain) && !memcmp(all[i].header+74,now.header+74,32))shared=true;
    }
    free(all);char path[256];uint8_t marker[36];memcpy(marker,"DXD1",4);mbedtls_sha256(now.header,RETURN_HEADER,marker+4,0);
    pathFor(path,root,"transactions",now.id,"deleted");if(!persist(path,marker,sizeof marker))return false;
    // Deletion is deliberately non-atomic: durable intent comes first. Failed
    // unlink leaves extra data, never removes a recovery file or another copy.
    pathFor(path,root,"staged",now.id,"working.bin");struct stat st;
    if(!stat(path,&st)){
        if(!returnVerifyFile(path,now.size,now.header+74) || unlink(path))return false;
    }
    if(!shared){
        char hash[65];hex(hash,now.header+74,32);pathFor(path,root,"payloads",hash,"bin");
        if(!stat(path,&st)){if(!returnVerifyFile(path,now.size,now.header+74) || unlink(path))return false;}
    }
    return true;
}

static bool makeDirectory(const char *path){if(!mkdir(path,0700))return true;struct stat s;return errno==EEXIST && !stat(path,&s) && S_ISDIR(s.st_mode);}
bool copyStage(const char *root,const uint8_t *ext,const uint8_t *original,const uint8_t *working,size_t size,char error[192],bool *duplicate){
    *duplicate=false;snprintf(error,192,"Could not keep this copy. Your live game is unchanged; keep existing recovery files.");
    if(!rootValid(root) || size<32768 || size>524288 || ext[114]>1 || ext[115]>64 || ext[180]>1 || !copyText(ext+116,ext[115],64))return false;
    for(unsigned i=116+ext[115];i<180;i++)if(ext[i])return false;
    for(unsigned i=181;i<RECEIVE_HEADER;i++)if(ext[i])return false;
    uint64_t utc=read64(ext+106);if(utc && (utc<946684800ULL || utc>4133980800ULL))return false;
    SavedCopy c={0};memcpy(c.header,ext,RETURN_HEADER);hex(c.id,ext+4,16);
    uint8_t digest[32];
    if(!header(&c) || c.size!=size || !returnValidate(ext,RETURN_HEADER,c.title,0,(uint32_t)size,ext+42,working) ||
       mbedtls_sha256(original,size,digest,0) || memcmp(digest,ext+42,32))return false;
    SavedCopy *existing=calloc(COPY_LIMIT,sizeof *existing);if(!existing)return false;
    int count=copyList(root,existing);bool sameId=false;
    if(count<0){free(existing);return false;}
    for(int i=0;i<count;i++){
        if(!strcmp(existing[i].id,c.id))sameId=true;
        if(existing[i].valid && !existing[i].uncertain && !existing[i].removed && existing[i].working && existing[i].recovery &&
           existing[i].title==c.title && !memcmp(existing[i].header+42,ext+42,64))*duplicate=true;
    }
    free(existing);
    if(count==COPY_LIMIT && !sameId){snprintf(error,192,"Saved-copy history is full. Keep recovery files and move older complete sets to independent storage first.");return false;}
    if(!makeDirectory(root))return false;
    char path[256];const char *dirs[]={"recovery","payloads","transactions"};
    for(unsigned i=0;i<3;i++){snprintf(path,sizeof path,"%s/%s",root,dirs[i]);if(!makeDirectory(path))return false;}
    uint64_t need=8192;char hashes[2][65];hex(hashes[0],ext+42,32);hex(hashes[1],ext+74,32);
    for(unsigned i=0;i<2;i++){
        pathFor(path,root,i?"payloads":"recovery",hashes[i],i?"bin":"original.bin");struct stat st;
        if(!stat(path,&st)){if(!returnVerifyFile(path,size,ext+(i?74:42)))return false;}
        else if(errno==ENOENT)need+=size;else return false;
    }
    struct statvfs space;if(statvfs(root,&space) || (uint64_t)space.f_bavail*space.f_frsize<need){snprintf(error,192,"Not enough free SD space. Existing recovery copies and your live game remain safe.");return false;}
    pathFor(path,root,"recovery",hashes[0],"original.bin");if(!returnWriteFile(path,original,size,ext+42))return false;
    pathFor(path,root,"payloads",hashes[1],"bin");if(!returnWriteFile(path,working,size,ext+74))return false;
    // Persist the immutable base record before optional display metadata. A crash
    // can leave a safe copy with unavailable dates, never a fabricated date.
    pathFor(path,root,"transactions",c.id,"dxr");if(!persist(path,ext,RETURN_HEADER))return false;
    uint8_t info[COPY_INFO]={0};memcpy(info,"DXI1",4);memcpy(info+4,ext+106,8);info[12]=ext[114];info[13]=ext[115];memcpy(info+14,ext+116,ext[115]);info[78]=ext[180];
    if(mbedtls_sha256(ext,RETURN_HEADER,info+128,0) || mbedtls_sha256(info,160,info+160,0))return false;
    pathFor(path,root,"transactions",c.id,"info");return persist(path,info,sizeof info);
}

bool copyActionAllowed(const SavedCopy *c,int action){
    if(!c || action<0 || action>4)return false;
    if(action==0 || action==3)return true;
    if(action==1)return false; // No title is hardware-qualified for live restore.
    if(!c->valid || c->uncertain)return false;
    if(action==2)return c->working || c->recovery;
    return c->working && c->recovery && !c->removed;
}
