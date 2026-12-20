#include "restore.h"
#include "copy_catalog.h"
#include <mbedtls/sha256.h>
#include <dirent.h>
#include <errno.h>
#include <fcntl.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>
__attribute__((weak)) void restoreProgress(RestoreResult r){(void)r;}
static RestoreResult report(RestoreState s,const char *message,const char *step){return (RestoreResult){s,message,step,0,false};}
static bool identifier(const char *id){return id && strlen(id)==32 && strspn(id,"0123456789abcdef")==32;}
static bool exact(const char *path,u8 *bytes,size_t size){
    FILE *f=fopen(path,"rb");if(!f)return false;
    bool ok=fread(bytes,1,size,f)==size && fgetc(f)==EOF && !ferror(f);
    if(fclose(f))ok=false;
    return ok;
}
static void pathFor(const RestorePlan *p,char out[256],const char *dir,const char *suffix){
    snprintf(out,256,"%s/%s/%s.%s",p->root,dir,p->transaction,suffix);
}
int restoreList(const char *root,char ids[RESTORE_LIMIT][33]){
    char path[256];if(strlen(root)>130)return -1;snprintf(path,sizeof path,"%s/transactions",root);
    DIR *dir=opendir(path);if(!dir)return errno==ENOENT?0:-1;struct dirent *entry;int count=0,seen=0;
    errno=0;
    while((entry=readdir(dir))){
        if(++seen>128){count=-1;break;}
        if(strlen(entry->d_name)!=36 || strcmp(entry->d_name+32,".dxr"))continue;
        char id[33];memcpy(id,entry->d_name,32);id[32]=0;if(!identifier(id))continue;
        if(count==RESTORE_LIMIT){count=-1;break;}memcpy(ids[count++],id,33);
    }
    if(errno)count=-1;
    if(closedir(dir))count=-1;
    if(count>1)for(int i=0;i<count;i++)for(int j=i+1;j<count;j++)if(strcmp(ids[i],ids[j])>0){char temp[33];memcpy(temp,ids[i],33);memcpy(ids[i],ids[j],33);memcpy(ids[j],temp,33);}
    return count;
}
// Append-only, bounded audit records. Incomplete history is never silently repaired.
// 4-byte magic, mode, phase, 2 reserved, SHA256(header), observed live SHA256.
static bool history(const RestorePlan *p,u8 phase,int *last){
    char path[256];pathFor(p,path,"transactions","restore.log");
    FILE *f=fopen(path,"rb");u8 record[72],digest[32];unsigned records=0;*last=0;
    if(mbedtls_sha256(p->header,RETURN_HEADER,digest,0))return false;
    if(f){
        size_t n;
        while((n=fread(record,1,sizeof record,f))){
            if(n!=sizeof record || ++records>16 || memcmp(record,"DXJ2",4) || record[4]>1 || record[5]<1 || record[5]>4 ||
               record[6] || record[7] || memcmp(record+8,digest,32)){fclose(f);return false;}
            *last=record[5];
        }
        bool ok=!ferror(f);if(fclose(f))ok=false;if(!ok)return false;
    }else if(errno!=ENOENT)return false;
    if(!phase)return true;
    if(records>=16 || (phase==1 && records>14))return false;
    memcpy(record,"DXJ2",4);record[4]=p->recovery;record[5]=phase;record[6]=record[7]=0;
    memcpy(record+8,digest,32);memcpy(record+40,p->observed,32);
    int fd=open(path,O_WRONLY|O_CREAT|O_APPEND,0600);if(fd<0)return false;
    ssize_t n=write(fd,record,sizeof record);bool ok=n==(ssize_t)sizeof record && fsync(fd)==0;
    if(close(fd))ok=false;
    return ok;
}
RestoreResult restoreInspect(RestorePlan *p,Game game,const char *root,const char *id,bool recovery){
    if(!silverLayout(game))return report(RestoreAttention,"This restore adapter supports installed Pokemon Silver VC only. Other titles and game cards are blocked.","title/media/file layout");
    if(!identifier(id) || strlen(root)>130)return report(RestoreAttention,"Choose a valid staged transaction.","transaction identity");
    p->game=game;p->recovery=recovery;
    // Callers can pass the plan's own strings for revalidation.
    memmove(p->root,root,strlen(root)+1);memmove(p->transaction,id,33);
    char path[256],title[17],diskId[33];u8 hash[32];
    pathFor(p,path,"transactions","dxr");
    if(!exact(path,p->header,RETURN_HEADER))return report(RestoreAttention,"The staging record is missing, damaged or incomplete. Keep all recovery files.","staging record");
    for(unsigned i=0;i<16;i++)snprintf(diskId+i*2,3,"%02x",p->header[4+i]);
    snprintf(title,sizeof title,"%016llX",(unsigned long long)game.id);
    u32 length=(u32)p->header[38]|(u32)p->header[39]<<8|(u32)p->header[40]<<16|(u32)p->header[41]<<24;
    if(strcmp(id,diskId) || memcmp(p->header,"DXR1",4) || memcmp(p->header+20,title,16) || p->header[36] ||
       p->header[37]!=13 || length!=SILVER_SAVE_SIZE)
        return report(RestoreAttention,"The staged copy belongs to another game or save format. Nothing will be replaced.","record/title/format/length");
    pathFor(p,path,"recovery","original.bin");
    if(!copyRead(root,id,p->header,true,p->original,SILVER_SAVE_SIZE) || mbedtls_sha256(p->original,SILVER_SAVE_SIZE,hash,0) || memcmp(hash,p->header+42,32))
        return report(RestoreAttention,"The independent recovery copy could not be verified. Restoration is blocked.","recovery file/hash");
    if(!recovery){
        pathFor(p,path,"staged","working.bin");
        if(!copyRead(root,id,p->header,false,p->working,SILVER_SAVE_SIZE) || !returnValidate(p->header,RETURN_HEADER,game.id,game.media,game.size,p->header+42,p->working))
            return report(RestoreAttention,"The working copy is missing or damaged. Keep the recovery copy; do not restore this file.","working file/hash");
    }
    u8 current[SILVER_SAVE_SIZE];RestoreResult read=silverRead(game,current);if(read.state!=RestoreReady)return read;
    if(mbedtls_sha256(current,sizeof current,p->observed,0))return report(RestoreAttention,"Could not verify the current game save.","current fingerprint");
    int last;
    if(!history(p,0,&last))return report(RestoreRecoveryNeeded,"Restore history is incomplete or full. Keep all files for review; no automatic repair.","audit history");
    if(!recovery && (last==1 || last==3))return report(RestoreRecoveryNeeded,"An earlier restore may have stopped. Review recovery separately; do not assume the game save is safe.","unfinished attempt");
    if(!recovery && memcmp(p->observed,p->header+42,32))
        return report(RestoreAttention,"The game changed since this copy was prepared. Newer progress might be overwritten. Review a fresh copy before restoring.","changed baseline");
    if(recovery && !memcmp(p->observed,p->header+42,32))
        return report(RestoreAttention,"The game already matches this recovery copy. No write is needed.","already recovered");
    return report(RestoreReady,recovery?
        "Recovery copy verified. Recovery would replace current game progress with the saved original.":
        silverLiveEnabled()?"Working copy, recovery backup and current Silver save match all checks. Review before replacing live progress.":
        "Working copy, recovery backup and current Silver save match all checks. Live writes remain locked.","dry-run ready");
}
RestoreResult restoreRun(RestorePlan *p,bool confirmed,bool dryRun){
    u8 previous[32];memcpy(previous,p->observed,32);
    RestoreResult review=restoreInspect(p,p->game,p->root,p->transaction,p->recovery);
    if(review.state!=RestoreReady)return review;
    if(dryRun)return report(RestoreReady,"Dry run passed. No live progress was replaced. Keep the verified recovery copy.","dry run only");
    if(!confirmed)return report(RestoreAttention,"Confirmation is required. The game has not been changed.","confirmation");
    if(memcmp(previous,p->observed,32))return report(RestoreAttention,"The game changed after your review. Review again before replacing progress.","changed after review");
    if(!silverLiveEnabled())return report(RestoreLocked,"Live restore and recovery are locked pending adapter review and an independent disposable hardware backup.","safety gate");
    int last;if(!history(p,1,&last))return report(RestoreAttention,"Could not preserve the restore attempt record. The live save was not written.","audit before write");
    restoreProgress(report(RestoreWriting,"Restoring the verified copy. Keep the console on; do not remove its SD card.","live write"));
    RestoreResult write=silverWrite(p->game,p->recovery?p->original:p->working,p->observed);
    u8 phase=write.state==RestoreVerified?2:write.touched?3:4;
    if(!history(p,phase,&last))return (RestoreResult){write.touched?RestoreRecoveryNeeded:RestoreAttention,
        "Could not save the final restore record. Keep all files and review the game state.","audit after attempt",0,write.touched};
    return write;
}
