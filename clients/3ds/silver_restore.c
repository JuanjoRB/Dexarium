// Original Dexarium adapter. API semantics checked against installed libctru fs.h.
// No Checkpoint restore code or assets copied. Hardware qualification is pending.
#include "restore.h"
#include "lifecycle.h"
#include <mbedtls/sha256.h>
#include <string.h>
#if defined(__3DS__) && defined(DEXARIUM_RESTORE_HOST_TEST)
#error The mock-only restore gate must never be used in a console build
#endif
static RestoreResult result(RestoreState state,const char *message,const char *step,Result code,bool touched){
    return (RestoreResult){state,message,step,code,touched};
}
bool silverLiveEnabled(void){
#ifdef DEXARIUM_RESTORE_HOST_TEST
    return true; // Only mock FS services are linked in the dedicated host test.
#else
    return false; // Review + independent disposable hardware backup required first.
#endif
}
bool silverLayout(Game g){
    return g.media==0 && g.id==0x0004000000172700ULL && g.size==SILVER_SAVE_SIZE && g.filename && !strcmp(g.filename,"/sav.dat");
}
static Result openSilver(Game g,FS_Archive *archive){
    u32 path[]={MEDIATYPE_SD,(u32)g.id,(u32)(g.id>>32)};
    return FSUSER_OpenArchive(archive,ARCHIVE_USER_SAVEDATA,(FS_Path){PATH_BINARY,12,path});
}
static Result readSilverFile(Handle file,u8 *out){
    u64 size=0;Result r=FSFILE_GetSize(file,&size);if(R_FAILED(r))return r;
    if(size!=SILVER_SAVE_SIZE)return -1;
    for(u32 at=0;at<SILVER_SAVE_SIZE;){
        u32 count=SILVER_SAVE_SIZE-at;if(count>4096)count=4096;u32 got=0;
        r=FSFILE_Read(file,&got,at,out+at,count);if(R_FAILED(r))return r;if(got!=count)return -2;at+=got;
    }
    return 0;
}
RestoreResult silverRead(Game g,u8 out[SILVER_SAVE_SIZE]){
    if(!silverLayout(g))return result(RestoreAttention,"Only the supported installed Silver VC title can be reviewed.","layout",0,false);
    FS_Archive archive;Handle file;Result r=openSilver(g,&archive);
    if(R_FAILED(r))return result(RestoreAttention,"Could not open Silver's save. Close the game and retry.","open archive",r,false);
    r=FSUSER_OpenFile(&file,archive,fsMakePath(PATH_ASCII,"/sav.dat"),FS_OPEN_READ,0);
    if(R_FAILED(r)){FSUSER_CloseArchive(archive);return result(RestoreAttention,"Could not open Silver's save file.","open file",r,false);}
    Result read=readSilverFile(file,out),closed=FSFILE_Close(file),closedArchive=FSUSER_CloseArchive(archive);
    if(R_FAILED(read) || R_FAILED(closed) || R_FAILED(closedArchive))
        return result(RestoreAttention,"Silver's complete save could not be verified.","read/close",R_FAILED(read)?read:R_FAILED(closed)?closed:closedArchive,false);
    return result(RestoreReady,"Complete Silver save read. Nothing changed.","read",0,false);
}
static bool continuing(unsigned epoch){return aptMainLoop() && !aptShouldClose() && epoch==linkInterruption();}
RestoreResult silverWrite(Game g,const u8 data[SILVER_SAVE_SIZE],const u8 expected[32]){
    if(!silverLayout(g) || !silverLiveEnabled())return result(RestoreLocked,"Live writes are locked pending adapter review and a disposable hardware backup.","safety gate",0,false);
    u8 current[SILVER_SAVE_SIZE],digest[32];FS_Archive archive;Handle file;Result r;
    unsigned epoch=linkInterruption();bool touched=false;const char *step="open archive";
    if(!continuing(epoch))return result(RestoreAttention,"Cancelled before writing. Live save unchanged.","interrupted",0,false);
    r=openSilver(g,&archive);if(R_FAILED(r))return result(RestoreAttention,"Silver's save could not be opened.",step,r,false);
    // Existing exact file only: no create, delete, truncate, SetSize or unrelated files.
    step="open existing file";r=FSUSER_OpenFile(&file,archive,fsMakePath(PATH_ASCII,"/sav.dat"),FS_OPEN_READ|FS_OPEN_WRITE,0);
    if(R_FAILED(r)){FSUSER_CloseArchive(archive);return result(RestoreAttention,"Silver's save could not be opened for restoration.",step,r,false);}
    step="baseline on write handle";r=readSilverFile(file,current);
    if(R_FAILED(r) || mbedtls_sha256(current,sizeof current,digest,0) || memcmp(digest,expected,32)){
        FSFILE_Close(file);FSUSER_CloseArchive(archive);
        return result(RestoreAttention,"Newer game progress might be overwritten. Review the current save again.",step,r,false);
    }
    step="write";
    for(u32 at=0;at<SILVER_SAVE_SIZE;){
        if(!continuing(epoch)){r=-3;step="interrupted write";goto failed;}
        u32 count=SILVER_SAVE_SIZE-at;if(count>4096)count=4096;u32 written=0;
        touched=true; // Even an error can have written some bytes.
        r=FSFILE_Write(file,&written,at,data+at,count,0);
        if(R_FAILED(r) || written!=count){if(!R_FAILED(r))r=-4;goto failed;}at+=written;
    }
    if(!continuing(epoch)){r=-3;step="interrupted before flush";goto failed;}
    step="flush";r=FSFILE_Flush(file);if(R_FAILED(r))goto failed;
    step="close file";r=FSFILE_Close(file);file=0;if(R_FAILED(r))goto failed;
    if(!continuing(epoch)){r=-3;step="interrupted before commit";goto failed;}
    step="commit archive";r=FSUSER_ControlArchive(archive,ARCHIVE_ACTION_COMMIT_SAVE_DATA,NULL,0,NULL,0);
    if(R_FAILED(r))goto failed;
    step="close archive";r=FSUSER_CloseArchive(archive);archive=0;if(R_FAILED(r))goto failed;
    // No secure-value mutation: Silver VC policy still requires hardware review.
    if(!continuing(epoch))return result(RestoreRecoveryNeeded,"Save state is uncertain. Keep the recovery copy and review recovery.","interrupted before readback",-3,true);
    RestoreResult check=silverRead(g,current);
    if(check.state!=RestoreReady || memcmp(current,data,SILVER_SAVE_SIZE))
        return result(RestoreRecoveryNeeded,"The written save could not be verified. Keep recovery files; do not assume restoration succeeded.","reopened readback",check.code,true);
    return result(RestoreVerified,"Every byte matches after reopening the game save. Recovery copy retained.","verified readback",0,true);
failed:
    if(file)FSFILE_Close(file);
    if(archive)FSUSER_CloseArchive(archive);
    return result(touched?RestoreRecoveryNeeded:RestoreAttention,touched?
        "Game save state is uncertain. Do not keep playing; retain all recovery files.":"Stopped before writing. Live save unchanged.",step,r,touched);
}
