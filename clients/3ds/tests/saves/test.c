#include <assert.h>
#include <stdio.h>
#include <string.h>
#include "../../games.h"
#include "../../title_layout.h"
static Game current;
static int mode,files,archives,reads;
static u64 actual;
static const char *opened;
Result FSUSER_OpenArchive(FS_Archive *a,unsigned kind,FS_Path p){
    assert(kind==ARCHIVE_USER_SAVEDATA && p.type==PATH_BINARY && p.size==12);
    assert(((const u32*)p.data)[0]==MEDIATYPE_SD);
    if(mode==1)return -1;*a=1;return 0;
}
Result FSUSER_OpenFile(Handle *f,FS_Archive a,FS_Path p,unsigned flags,unsigned attr){
    assert(a==1 && flags==FS_OPEN_READ && attr==0);opened=p.data;
    if(mode==2)return -2;*f=2;return 0;
}
Result FSFILE_GetSize(Handle f,u64 *n){assert(f==2);*n=actual;return mode==3?-3:0;}
Result FSFILE_Read(Handle f,u32 *got,u64 offset,void *out,u32 n){
    assert(f==2 && offset==0 && n==current.size);reads++;
    *got=mode==5?n-1:n;
    for(u32 i=0;i<*got;i++)((u8*)out)[i]=(u8)(i*13+5);
    return mode==4?-4:0;
}
Result FSFILE_Close(Handle f){assert(f==2);files++;return 0;}
Result FSUSER_CloseArchive(FS_Archive a){assert(a==1);archives++;return 0;}
int main(void){
    unsigned passed=0;u8 buffer[32784+8];
    for(unsigned i=8;i<14;i++){
        current=(Game){.id=0x0004000000000000ULL|titles[i].low,.name=titles[i].name,.size=titles[i].size,.filename=titles[i].filename};
        assert(titles[i].installedOnly && !strcmp(current.filename,"/sav.dat"));
        assert(current.size==(i<11?32768:32784));
        for(mode=0;mode<8;mode++){
            files=archives=reads=0;opened=NULL;memset(buffer,0xCD,sizeof buffer);
            actual=mode==6?current.size-1:mode==7?current.size+1:current.size;
            bool ok=readArchiveSave(current,buffer);
            assert(ok==(mode==0));
            assert(archives==(mode==1?0:1));assert(files==(mode==1 || mode==2?0:1));
            if(mode!=1)assert(!strcmp(opened,"/sav.dat"));
            for(unsigned n=current.size;n<sizeof buffer;n++)assert(buffer[n]==0xCD);
            if(ok)for(unsigned n=0;n<current.size;n++)assert(buffer[n]==(u8)(n*13+5));
            if(mode==1)assert(strstr(gameReadError(),"Archive open"));
            if(mode==2)assert(strstr(gameReadError(),"File open"));
            if(mode==3)assert(strstr(gameReadError(),"size query"));
            if(mode==4)assert(strstr(gameReadError(),"File read failed"));
            if(mode==5)assert(strstr(gameReadError(),"Short read"));
            if(mode>=6){assert(strstr(gameReadError(),"Unexpected size"));assert(reads==0);}
            passed++;
        }
    }
    // Filename selection must remain independent even for equal-sized buffers.
    current.filename="/main";mode=0;actual=current.size;assert(readArchiveSave(current,buffer));assert(!strcmp(opened,"/main"));
    printf("Passed %u VC extraction cases, suffix bytes, bounds, diagnostics and read-only handle cleanup\n",passed);
}
