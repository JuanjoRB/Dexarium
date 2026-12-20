#define _DARWIN_C_SOURCE
#include "../../restore.h"
#include <mbedtls/sha256.h>
#include <assert.h>
#include <dirent.h>
#include <fcntl.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>
static u8 live[SILVER_SAVE_SIZE],original[SILVER_SAVE_SIZE],working[SILVER_SAVE_SIZE],h[RETURN_HEADER];
static const char *id="1f000000000000000000000000000000";
static Game silver={.id=0x0004000000172700ULL,.name="Silver VC",.size=SILVER_SAVE_SIZE,.filename="/sav.dat"};
enum Fault {Fine,OpenFail,FileFail,SizeFail,ReadFail,ShortWrite,WriteFail,Interrupted,FlushFail,CloseFail,CommitFail,ArchiveCloseFail,ReadbackMismatch,ShortReadback,ReadbackOpenFail,ChangedOnWriteHandle,InterruptedBeforeCommit};
static enum Fault fault;
static unsigned writes,flushes,commits,opened,epoch;
static bool archiveOpen,fileOpen,writable,committed;
unsigned linkInterruption(void){return epoch;}
bool aptMainLoop(void){return true;}
bool aptShouldClose(void){return false;}
Result FSUSER_OpenArchive(FS_Archive *a,unsigned kind,FS_Path p){
    assert(!archiveOpen && kind==ARCHIVE_USER_SAVEDATA && p.type==PATH_BINARY && p.size==12);
    const u32 *v=p.data;assert(v[0]==MEDIATYPE_SD && v[1]==0x172700 && v[2]==0x00040000);
    if(fault==OpenFail || (committed && fault==ReadbackOpenFail))return -10;
    *a=1;archiveOpen=true;opened++;return 0;
}
Result FSUSER_OpenFile(Handle *f,FS_Archive a,FS_Path p,unsigned flags,unsigned attr){
    assert(archiveOpen && !fileOpen && a==1 && p.type==PATH_ASCII && !strcmp(p.data,"/sav.dat") && !attr);
    assert(flags==FS_OPEN_READ || flags==(FS_OPEN_READ|FS_OPEN_WRITE));
    if(fault==FileFail)return -11;
    *f=2;fileOpen=true;writable=(flags&FS_OPEN_WRITE)!=0;return 0;
}
Result FSFILE_GetSize(Handle f,u64 *size){assert(fileOpen && f==2);*size=fault==SizeFail?32768:SILVER_SAVE_SIZE;return 0;}
Result FSFILE_Read(Handle f,u32 *got,u64 offset,void *out,u32 n){
    assert(fileOpen && f==2 && offset+n<=SILVER_SAVE_SIZE && n<=4096);
    if(fault==ReadFail)return -12;
    *got=(committed && fault==ShortReadback)?n-1:n;memcpy(out,live+offset,*got);
    if((committed && fault==ReadbackMismatch) || (writable && fault==ChangedOnWriteHandle))((u8*)out)[0]^=1;
    return 0;
}
Result FSFILE_Write(Handle f,u32 *got,u64 offset,const void *in,u32 n,u32 flags){
    assert(fileOpen && writable && f==2 && flags==0 && offset+n<=SILVER_SAVE_SIZE && n<=4096);
    writes++;*got=fault==ShortWrite?n-1:n;memcpy(live+offset,in,*got);
    if(fault==Interrupted)epoch++;
    return fault==WriteFail?-13:0;
}
Result FSFILE_Flush(Handle f){assert(fileOpen && writable && f==2);flushes++;return fault==FlushFail?-14:0;}
Result FSFILE_Close(Handle f){
    assert(fileOpen && f==2);fileOpen=false;
    if(writable && fault==InterruptedBeforeCommit)epoch++;
    return writable && fault==CloseFail?-15:0;
}
Result FSUSER_CloseArchive(FS_Archive a){assert(archiveOpen && !fileOpen && a==1);archiveOpen=false;return committed && fault==ArchiveCloseFail?-16:0;}
Result FSUSER_ControlArchive(FS_Archive a,unsigned action,void *input,u32 n,void *out,u32 size){
    assert(archiveOpen && !fileOpen && a==1 && action==ARCHIVE_ACTION_COMMIT_SAVE_DATA && !input && !n && !out && !size);
    commits++;if(fault==CommitFail)return -17;committed=true;return 0;
}
static void reset(void){fault=Fine;writes=flushes=commits=opened=epoch=0;archiveOpen=fileOpen=writable=committed=false;memcpy(live,original,sizeof live);}
static void path(char out[256],const char *root,const char *dir,const char *suffix){snprintf(out,256,"%s/%s/%s.%s",root,dir,id,suffix);}
static void fillHeader(void){
    memset(h,0,sizeof h);memcpy(h,"DXR1",4);h[4]=31;memcpy(h+20,"0004000000172700",16);h[37]=13;h[38]=16;h[39]=128;
    assert(!mbedtls_sha256(original,sizeof original,h+42,0));assert(!mbedtls_sha256(working,sizeof working,h+74,0));
}
static void put(const char *p,const u8 *bytes,size_t size){FILE *f=fopen(p,"wb");assert(f);assert(fwrite(bytes,1,size,f)==size);assert(!fclose(f));}
static void clean(const char *root){
    char p[256];const char *dir[]={"recovery","staged","transactions","transactions"},*suffix[]={"original.bin","working.bin","dxr","restore.log"};
    for(unsigned i=0;i<4;i++){path(p,root,dir[i],suffix[i]);unlink(p);}
    for(unsigned i=0;i<3;i++){snprintf(p,sizeof p,"%s/%s",root,dir[i]);rmdir(p);}assert(!rmdir(root));
}
static void stage(const char *root){char error[192];assert(stageReturn(root,h,original,working,sizeof working,error));}
int main(void){
    memset(original,0x51,sizeof original);memset(working,0x6A,sizeof working);
    for(unsigned i=32768;i<SILVER_SAVE_SIZE;i++)original[i]=working[i]=(u8)(0xA0+i-32768);
    fillHeader();RestorePlan *plan=calloc(1,sizeof *plan);assert(plan);unsigned cases=0;
    // Layout/identity gates run before even opening an archive.
    for(unsigned i=0;i<5;i++){
        reset();Game wrong=silver;if(i==0)wrong.id--;if(i==1)wrong.media=1;if(i==2)wrong.media=2;if(i==3)wrong.filename="/main";if(i==4)wrong.size=32768;
        RestoreResult r=restoreInspect(plan,wrong,"/tmp",id,false);assert(r.state==RestoreAttention && !opened && !writes);cases++;
    }
    for(unsigned test=0;test<11;test++){
        char root[]="/tmp/dexarium-restore-check-XXXXXX";assert(mkdtemp(root));reset();stage(root);char p[256];
        if(test==1){h[20]^=1;path(p,root,"transactions","dxr");put(p,h,sizeof h);fillHeader();}
        if(test==2){path(p,root,"recovery","original.bin");put(p,working,sizeof working);}
        if(test==3){path(p,root,"staged","working.bin");put(p,working,sizeof working-1);}
        if(test==4){path(p,root,"transactions","dxr");put(p,h,105);}
        if(test==5)live[10]^=1;
        if(test==6){path(p,root,"staged","working.bin");put(p,original,sizeof original);}
        if(test==7){h[4]^=1;path(p,root,"transactions","dxr");put(p,h,sizeof h);fillHeader();}
        if(test==8){path(p,root,"recovery","original.bin");unlink(p);}
        if(test==9){path(p,root,"transactions","restore.log");put(p,(u8*)"partial",7);}
        if(test==10){h[37]=12;path(p,root,"transactions","dxr");put(p,h,sizeof h);fillHeader();}
        RestoreResult r=restoreInspect(plan,silver,root,id,false);
        if(!test){
            assert(r.state==RestoreReady);r=restoreRun(plan,true,true);assert(r.state==RestoreReady);
            assert(!memcmp(live,original,sizeof live) && !writes && !commits);
            r=restoreRun(plan,false,false);assert(r.state==RestoreAttention && !writes);
            if(!silverLiveEnabled()){r=restoreRun(plan,true,false);assert(r.state==RestoreLocked && !writes);}
        }else assert(r.state==RestoreAttention || r.state==RestoreRecoveryNeeded);
        assert(!writes && !fileOpen && !archiveOpen);clean(root);cases++;
    }
#ifdef DEXARIUM_RESTORE_HOST_TEST
    for(fault=Fine;fault<=InterruptedBeforeCommit;){
        enum Fault selected=fault;char root[]="/tmp/dexarium-restore-write-XXXXXX";assert(mkdtemp(root));reset();stage(root);
        assert(restoreInspect(plan,silver,root,id,false).state==RestoreReady);fault=selected;
        RestoreResult r=restoreRun(plan,true,false);
        if(selected==Fine){
            assert(r.state==RestoreVerified && writes==9 && flushes==1 && commits==1 && committed && !memcmp(live,working,sizeof live));
            unsigned before=writes;assert(restoreRun(plan,true,false).state==RestoreAttention && writes==before); // No duplicate write.
        }else if(selected<=ReadFail || selected==ChangedOnWriteHandle){assert(r.state==RestoreAttention && !writes);}
        else{
            assert(r.state==RestoreRecoveryNeeded && writes>0);fault=Fine;
            assert(restoreInspect(plan,silver,root,id,false).state==RestoreRecoveryNeeded);
            assert(restoreInspect(plan,silver,root,id,true).state==RestoreReady);
            unsigned before=writes;assert(restoreRun(plan,false,false).state==RestoreAttention && writes==before);
            assert(restoreRun(plan,true,false).state==RestoreVerified);assert(!memcmp(live,original,sizeof live));
        }
        assert(!archiveOpen && !fileOpen);clean(root);cases++;fault=selected+1;
    }
    // Crash marker persisted before any uncertain write survives restart.
    {char root[]="/tmp/dexarium-restore-journal-XXXXXX";assert(mkdtemp(root));reset();stage(root);
     assert(restoreInspect(plan,silver,root,id,false).state==RestoreReady);u8 record[72]={0};memcpy(record,"DXJ2",4);record[5]=1;
     mbedtls_sha256(h,sizeof h,record+8,0);char p[256];path(p,root,"transactions","restore.log");put(p,record,sizeof record);
     assert(restoreInspect(plan,silver,root,id,false).state==RestoreRecoveryNeeded && !writes);clean(root);cases++;}
#endif
    // Revalidation of source files after review, and recovery if working bytes are corrupt.
    {char root[]="/tmp/dexarium-restore-recheck-XXXXXX";assert(mkdtemp(root));reset();stage(root);
     assert(restoreInspect(plan,silver,root,id,false).state==RestoreReady);char p[256];path(p,root,"staged","working.bin");put(p,working,32);
     assert(restoreRun(plan,true,false).state==RestoreAttention && !writes);
     live[0]^=1;assert(restoreInspect(plan,silver,root,id,true).state==RestoreReady);assert(restoreRun(plan,true,true).state==RestoreReady && !writes);
     clean(root);cases++;}
    // Recovery also refuses progress that changed after its separate review.
    {char root[]="/tmp/dexarium-recovery-stale-review-XXXXXX";assert(mkdtemp(root));reset();stage(root);
     live[0]^=1;assert(restoreInspect(plan,silver,root,id,true).state==RestoreReady);live[1]^=1;
     assert(restoreRun(plan,true,false).state==RestoreAttention && !writes && !commits);
     char p[256];path(p,root,"transactions","restore.log");assert(access(p,F_OK)!=0);clean(root);cases++;}
    // Reserve both start and completion records before permitting any live write.
    {char root[]="/tmp/dexarium-restore-full-audit-XXXXXX";assert(mkdtemp(root));reset();stage(root);
     char p[256];path(p,root,"transactions","restore.log");u8 record[72]={0};memcpy(record,"DXJ2",4);record[5]=4;
     assert(!mbedtls_sha256(h,sizeof h,record+8,0));FILE *f=fopen(p,"wb");assert(f);
     for(unsigned i=0;i<15;i++)assert(fwrite(record,1,sizeof record,f)==sizeof record);assert(!fclose(f));
     assert(restoreInspect(plan,silver,root,id,false).state==RestoreReady);
     RestoreResult r=restoreRun(plan,true,false);assert(r.state==(silverLiveEnabled()?RestoreAttention:RestoreLocked) && !writes);
     clean(root);cases++;}
    // Discovery keeps transaction selection explicit and rejects a renamed record.
    {char root[]="/tmp/dexarium-restore-discovery-XXXXXX";assert(mkdtemp(root));reset();char ids[RESTORE_LIMIT][33];assert(!restoreList(root,ids));stage(root);
     assert(restoreList(root,ids)==1 && !strcmp(ids[0],id));
     char p[256],other[256];path(p,root,"transactions","dxr");snprintf(other,sizeof other,"%s/transactions/2f000000000000000000000000000000.dxr",root);
     put(other,h,sizeof h);assert(restoreList(root,ids)==2 && !strcmp(ids[0],id));
     assert(restoreInspect(plan,silver,root,ids[1],false).state==RestoreAttention && !writes);unlink(other);clean(root);cases++;}
    // Bounded retention refuses new copies, never deletes any recovery or transaction.
    {char root[]="/tmp/dexarium-restore-retain-XXXXXX";assert(mkdtemp(root));char p[256];snprintf(p,sizeof p,"%s/recovery",root);assert(!mkdir(p,0700));
     for(unsigned i=0;i<8;i++){assert(returnCapacity(root));snprintf(p,sizeof p,"%s/recovery/%u.original.bin",root,i);put(p,original,sizeof original);}
     assert(!returnCapacity(root));for(unsigned i=0;i<8;i++){snprintf(p,sizeof p,"%s/recovery/%u.original.bin",root,i);assert(!access(p,F_OK));unlink(p);}
     snprintf(p,sizeof p,"%s/recovery",root);rmdir(p);rmdir(root);cases++;}
    free(plan);printf("Passed %u Silver restore cases (%s): identity, full suffix, dry run, confirmation, corruption, baseline, retention, recovery and write-failure gates. Hardware unverified.\n",cases,silverLiveEnabled()?"MOCK write backend":"PRODUCTION LOCK");
}
