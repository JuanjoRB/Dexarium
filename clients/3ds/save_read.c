// Archive-read path split from games.c; Dexarium modifications to Checkpoint.
// GPL-3.0-or-later with additional terms. See NOTICE and retained headers.
#include "games.h"
#include <stdio.h>
#include <string.h>
static char diagnostic[192]="Read failed. Save in game and retry.";
const char *gameReadError(void){return diagnostic;}
void gameReadFailure(const char *message){snprintf(diagnostic,sizeof diagnostic,"%s",message);}
bool readArchiveSave(Game g,u8 *out){
    if(!g.filename || g.size==0 || g.size>524288){gameReadFailure("File layout is unsupported. Nothing read or sent.");return false;}
    u32 path[]={g.media?MEDIATYPE_GAME_CARD:MEDIATYPE_SD,(u32)g.id,g.id>>32};
    FS_Archive archive;
    Result result=FSUSER_OpenArchive(&archive,ARCHIVE_USER_SAVEDATA,(FS_Path){PATH_BINARY,12,path});
    if(R_FAILED(result)){snprintf(diagnostic,sizeof diagnostic,"Archive open failed: 0x%08lX. Save in game first.",(unsigned long)(u32)result);return false;}
    Handle file;
    result=FSUSER_OpenFile(&file,archive,fsMakePath(PATH_ASCII,g.filename),FS_OPEN_READ,0);
    if(R_FAILED(result)){
        snprintf(diagnostic,sizeof diagnostic,"File open failed (%s): 0x%08lX.",g.filename,(unsigned long)(u32)result);
        FSUSER_CloseArchive(archive);return false;
    }
    u64 size=0;u32 got=0;bool ok=false;
    result=FSFILE_GetSize(file,&size);
    if(R_FAILED(result))snprintf(diagnostic,sizeof diagnostic,"File size query failed: 0x%08lX.",(unsigned long)(u32)result);
    else if(size!=g.size)snprintf(diagnostic,sizeof diagnostic,"Unexpected size for %s: expected %lu, found %llu. Nothing sent.",g.filename,(unsigned long)g.size,(unsigned long long)size);
    else{
        result=FSFILE_Read(file,&got,0,out,g.size);
        if(R_FAILED(result))snprintf(diagnostic,sizeof diagnostic,"File read failed: 0x%08lX (%lu/%lu bytes).",(unsigned long)(u32)result,(unsigned long)got,(unsigned long)g.size);
        else if(got!=g.size)snprintf(diagnostic,sizeof diagnostic,"Short read: expected %lu, received %lu. Nothing sent.",(unsigned long)g.size,(unsigned long)got);
        else{ok=true;gameReadFailure("Complete save read successfully.");}
    }
    FSFILE_Close(file);FSUSER_CloseArchive(archive);return ok;
}
