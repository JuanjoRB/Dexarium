#define _DARWIN_C_SOURCE
#include "../../copy_catalog.h"
#include <mbedtls/sha256.h>
#include <assert.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dirent.h>
#include <unistd.h>
#include <time.h>
#include <sys/statvfs.h>
static bool noSpace;
static int testSpace(const char *path,struct statvfs *space){if(statvfs(path,space))return -1;if(noSpace)space->f_bavail=0;return 0;}
#define statvfs(...) testSpace(__VA_ARGS__)
#include "../../copy_catalog.c"
#undef statvfs
static uint8_t original[32784],working[32784],h[106];
static void make(unsigned id){memset(h,0,sizeof h);memcpy(h,"DXR1",4);h[4]=id;memcpy(h+20,"0004000000172700",16);h[37]=13;h[38]=16;h[39]=128;assert(!mbedtls_sha256(original,sizeof original,h+42,0));assert(!mbedtls_sha256(working,sizeof working,h+74,0));}
static void clear(const char *root){
 const char *dirs[]={"recovery","staged","transactions","payloads"};char path[256];
 for(unsigned i=0;i<4;i++){snprintf(path,sizeof path,"%s/%s",root,dirs[i]);DIR *d=opendir(path);if(!d)continue;struct dirent *e;
  while((e=readdir(d)))if(strcmp(e->d_name,".") && strcmp(e->d_name,"..")){char file[512];snprintf(file,sizeof file,"%s/%s",path,e->d_name);unlink(file);}closedir(d);rmdir(path);
 }assert(!rmdir(root));
}
int main(void){
 setenv("TZ","UTC",1);tzset();
 memset(original,0x51,sizeof original);memset(working,0x6A,sizeof working);
 char root[]="/tmp/dexarium-copies-XXXXXX";assert(mkdtemp(root));SavedCopy *copies=calloc(COPY_LIMIT,sizeof *copies);assert(copies);
 assert(copyList(root,copies)==0);char error[192];make(1);assert(stageReturn(root,h,original,working,sizeof working,error));
 assert(copyList(root,copies)==1 && copies[0].valid && copies[0].working && copies[0].recovery);
 assert(!copies[0].received && !copies[0].hasInfo && !*copies[0].trainer);
 char date[64];assert(!copyDate(0,date,sizeof date) && !strcmp(date,"Date unavailable"));assert(copyDate(1797724800,date,sizeof date));
 assert(strstr(date,"2026-12-20"));assert(!copyDate(UINT64_MAX,date,sizeof date));
 assert(!copyKeep(root,&copies[0],"Named copy",false));assert(copyKeep(root,&copies[0],"Named copy",true));
 assert(copyList(root,copies)==1 && copies[0].kept && !strcmp(copies[0].name,"Named copy"));
 assert(copyKeep(root,&copies[0],"Other name",true));assert(!copyText((uint8_t*)"bad\nname",8,32));assert(!copyText((uint8_t*)"\xC0\xAF",2,32));
 assert(copyText((uint8_t*)"Pok\xC3\xA9mon",8,32));
 make(2);working[0]^=1;make(2);assert(stageReturn(root,h,original,working,sizeof working,error));
 assert(copyList(root,copies)==2);assert(!strcmp(copies[0].game,"Silver VC") && !strcmp(copies[1].game,"Silver VC"));
 uint8_t raw[32784];assert(copyRead(root,copies[1].id,copies[1].header,true,raw,sizeof raw) && !memcmp(raw,original,sizeof raw));
 // Extended receive records use actual recorded metadata; identical payloads
 // share verified blobs while the recovery file stays independently stored.
 uint8_t extended[RECEIVE_HEADER]={0};bool duplicate=false;working[2]^=1;make(3);memcpy(extended,h,sizeof h);
 uint64_t utc=1797724800;for(unsigned i=0;i<8;i++)extended[106+i]=(uint8_t)(utc>>(8*i));extended[115]=2;memcpy(extended+116,"JO",2);extended[180]=1;
 noSpace=true;assert(!copyStage(root,extended,original,working,sizeof working,error,&duplicate));noSpace=false;
 assert(copyStage(root,extended,original,working,sizeof working,error,&duplicate) && !duplicate);
 make(4);memcpy(extended,h,sizeof h);assert(copyStage(root,extended,original,working,sizeof working,error,&duplicate) && duplicate);
 assert(copyList(root,copies)==4 && copies[0].received==utc && copies[0].hasInfo && copies[0].fromDesktop && !copies[0].originKnown);
 assert(!strcmp(copies[0].trainer,"JO"));SavedCopy first=copies[0],second=copies[1];
 assert(copyKeep(root,&first,"My received copy",true));assert(!copyDelete(root,&first,false));
 assert(copyDelete(root,&first,true));assert(copyRead(root,second.id,second.header,false,raw,sizeof raw));
 assert(!copyRead(root,first.id,first.header,false,raw,sizeof raw));assert(copyRead(root,first.id,first.header,true,raw,sizeof raw));
 // Missing original after listing must still block deletion (fresh validation).
 char hash[65],protectedPath[256];hex(hash,second.header+42,32);snprintf(protectedPath,sizeof protectedPath,"%s/recovery/%s.original.bin",root,hash);
 assert(!unlink(protectedPath));assert(!copyDelete(root,&second,true));FILE *restore=fopen(protectedPath,"wb");assert(restore);assert(fwrite(original,1,sizeof original,restore)==sizeof original);fclose(restore);
 assert(copyDelete(root,&second,true));assert(copyRead(root,second.id,second.header,true,raw,sizeof raw));
 assert(!copyRead(root,second.id,second.header,false,raw,sizeof raw));
 assert(copyList(root,copies)==4 && copies[0].removed && copies[1].removed);
 // Stale selected records may not delete a different manifest.
 SavedCopy stale=first;stale.header[42]^=1;assert(!copyDelete(root,&stale,true));
 // Interrupted restore history prevents cleanup, even when all payloads exist.
 make(5);memcpy(extended,h,sizeof h);assert(copyStage(root,extended,original,working,sizeof working,error,&duplicate));
 assert(copyList(root,copies)==5);SavedCopy pending=copies[2];
 for(int i=0;i<5;i++)if(!strcmp(copies[i].id,"05000000000000000000000000000000"))pending=copies[i];
 char log[256];snprintf(log,sizeof log,"%s/transactions/%s.restore.log",root,pending.id);uint8_t journal[72]={0};memcpy(journal,"DXJ2",4);journal[5]=1;mbedtls_sha256(pending.header,106,journal+8,0);
 FILE *jf=fopen(log,"wb");assert(jf);assert(fwrite(journal,1,72,jf)==72);fclose(jf);assert(!copyDelete(root,&pending,true));
 // Display metadata is bound to the record and checksummed independently.
 make(6);memcpy(extended,h,sizeof h);assert(copyStage(root,extended,original,working,sizeof working,error,&duplicate));
 char infoPath[256];snprintf(infoPath,sizeof infoPath,"%s/transactions/06000000000000000000000000000000.info",root);
 FILE *meta=fopen(infoPath,"r+b");assert(meta);assert(!fseek(meta,4,SEEK_SET));int stamp=fgetc(meta);assert(!fseek(meta,4,SEEK_SET));fputc(stamp^1,meta);fclose(meta);
 assert(copyList(root,copies)==6);bool caught=false;
 for(int i=0;i<6;i++)if(!strcmp(copies[i].id,"06000000000000000000000000000000")){
  caught=true;assert(copies[i].uncertain && !copies[i].received && !*copies[i].trainer);assert(!copyActionAllowed(&copies[i],4));assert(!copyDelete(root,&copies[i],true));
 }
 assert(caught);assert(!copyActionAllowed(&first,1));assert(copyActionAllowed(&first,0));
 // Unsafe/incomplete original blocks valid recovery status and never deletes data.
 char path[256];snprintf(path,sizeof path,"%s/recovery/%s.original.bin",root,"02000000000000000000000000000000");FILE *f=fopen(path,"wb");assert(f);fputc(0,f);fclose(f);
 assert(copyList(root,copies)==6);bool damaged=false;for(int i=0;i<6;i++)if(!strcmp(copies[i].id,"02000000000000000000000000000000")){damaged=true;assert(!copies[i].recovery && !strcmp(copyStatus(&copies[i]),"Needs attention"));}assert(damaged);
 // The explicit catalog budget is bounded without pruning protected data.
 char full[]="/tmp/dexarium-copy-budget-XXXXXX";assert(mkdtemp(full));make(16);memcpy(extended,h,sizeof h);assert(copyStage(full,extended,original,working,sizeof working,error,&duplicate));
 for(unsigned i=17;i<80;i++){make(i);char tx[33],file[256];hex(tx,h+4,16);snprintf(file,sizeof file,"%s/transactions/%s.dxr",full,tx);FILE *m=fopen(file,"wb");assert(m);assert(fwrite(h,1,106,m)==106);fclose(m);}
 assert(copyList(full,copies)==COPY_LIMIT);make(80);memcpy(extended,h,sizeof h);assert(!copyStage(full,extended,original,working,sizeof working,error,&duplicate));
 assert(strstr(error,"history is full") && copyList(full,copies)==COPY_LIMIT);clear(full);
 free(copies);clear(root);puts("Passed browser/recorded dates, missing dates, repeated receives, deduplicated payloads, independent recovery, named retention, consent, cleanup references, insufficient space, stale records and interrupted-history protection");return 0;
}
