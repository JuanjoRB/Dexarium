// Dexarium modifications to Checkpoint archive, SMDH and TWLSaveTool SPI routines.
// GPL-3.0-or-later with additional terms. See NOTICE and retained headers.
#include "games.h"
#include "icon_pixels.h"
#include <3ds/services/pxidev.h>
#include <string.h>
#include <stdlib.h>

Game games[20];
static const struct {u32 low,size;const char *name;} titles[]={
    {0x55D00,0x65600,"X"},{0x55E00,0x65600,"Y"},
    {0x11C400,0x76000,"Omega Ruby"},{0x11C500,0x76000,"Alpha Sapphire"},
    {0x164800,0x6BE00,"Sun"},{0x175E00,0x6BE00,"Moon"},
    {0x1B5000,0x6CC00,"Ultra Sun"},{0x1B5100,0x6CC00,"Ultra Moon"},
    {0x171000,32768,"Red VC"},{0x171100,32768,"Blue VC"},{0x171200,32768,"Yellow VC"},
    {0x172600,32768,"Gold VC"},{0x172700,32768,"Silver VC"},{0x172800,32768,"Crystal VC"}
};
static const char *codes[]={"ADA","APA","CPU","IPK","IPG","IRB","IRA","IRE","IRD"};
static const char *names[]={"Diamond","Pearl","Platinum","HeartGold","SoulSilver","Black","White","Black 2","White 2"};
static Game identify(u64 id,u8 media){
    for(unsigned i=0;i<sizeof titles/sizeof *titles;i++)
        if(id==(0x0004000000000000ULL|titles[i].low) && (!media || titles[i].size>32768))
            return (Game){id,titles[i].name,titles[i].size,media,false};
    return (Game){0};
}
static Game card(void){
    FS_CardType type;
    bool present=false;
    if(R_FAILED(FSUSER_CardSlotIsInserted(&present)) || !present || R_FAILED(FSUSER_GetCardType(&type)))return (Game){0};
    if(type==CARD_CTR){
        u32 count; u64 id;
        if(R_SUCCEEDED(AM_GetTitleList(&count,MEDIATYPE_GAME_CARD,1,&id)) && count==1)return identify(id,1);
    }else if(type==CARD_TWL){
        u8 h[0x4000];
        if(R_SUCCEEDED(FSUSER_GetLegacyRomHeader(MEDIATYPE_GAME_CARD,0,h)) && h[15] && strchr("ESKJIDFO",h[15])){
            for(int i=0;i<9;i++)if(!memcmp(h+12,codes[i],3)){
                u64 id=0;
                for(int j=12;j<16;j++)id=(id<<8)|h[j];
                return (Game){id,names[i],524288,2,i>=3};
            }
        }
    }
    return (Game){0};
}
int scan(void){
    games[0]=card();
    int n=games[0].id?1:0;
    u32 count=0,read=0;
    if(R_FAILED(AM_GetTitleCount(MEDIATYPE_SD,&count)) || count>4096)return n?n:-1;
    if(!count)return n;
    u64 *ids=malloc(count*sizeof *ids);
    if(!ids || R_FAILED(AM_GetTitleList(&read,MEDIATYPE_SD,count,ids))){free(ids);return n?n:-1;}
    for(u32 i=0;i<read && n<20;i++){
        Game g=identify(ids[i],0);
        if(g.id)games[n++]=g;
    }
    free(ids);
    return n;
}

// Only FLASH READ (03h). IR cartridges need the one-byte pass-through prefix.
static bool flash(Game g,u8 *out){
    if(R_FAILED(pxiDevInit()))return false;
    u8 op=pxiDevMakeTransferOption(BAUDRATE_4MHZ,BUSMODE_1BIT);
    u64 wait=pxiDevMakeWaitOperation(WAIT_NONE,DEASSERT_NONE,0),zero=0;
    PXIDEV_SPIBuffer prefix={&zero,g.infrared?1U:0U,g.infrared?pxiDevMakeTransferOption(BAUDRATE_1MHZ,BUSMODE_1BIT):op,wait};
    PXIDEV_SPIBuffer empty={NULL,0,op,wait},end={&zero,0,op,wait};
    bool ok=true;
    for(u32 pos=0;pos<g.size;pos+=4096){
        u8 cmd[]={3,pos>>16,pos>>8,pos};
        PXIDEV_SPIBuffer command={cmd,4,op,wait},answer={out+pos,4096,op,wait};
        if(R_FAILED(PXIDEV_SPIMultiWriteRead(&prefix,&command,&answer,&empty,&empty,&end))){ok=false;break;}
    }
    pxiDevExit();
    return ok;
}
bool readGame(Game g,u8 *out){
    if(g.media && card().id!=g.id)return false;
    if(g.media==2)return flash(g,out) && card().id==g.id;
    u32 path[]={g.media?MEDIATYPE_GAME_CARD:MEDIATYPE_SD,(u32)g.id,g.id>>32};
    FS_Archive archive;
    if(R_FAILED(FSUSER_OpenArchive(&archive,ARCHIVE_USER_SAVEDATA,(FS_Path){PATH_BINARY,12,path})))return false;
    Handle file;
    bool ok=false;
    if(R_SUCCEEDED(FSUSER_OpenFile(&file,archive,fsMakePath(PATH_ASCII,g.size==32768?"/sav.dat":"/main"),FS_OPEN_READ,0))){
        u64 size; u32 got;
        ok=R_SUCCEEDED(FSFILE_GetSize(file,&size)) && size==g.size &&
            R_SUCCEEDED(FSFILE_Read(file,&got,0,out,g.size)) && got==g.size;
        FSFILE_Close(file);
    }
    FSUSER_CloseArchive(archive);
    return ok && (!g.media || card().id==g.id);
}

// Raster order matches titles[] followed by the DS product-code table.
extern const u16 dexarium_covers[];
const u16 *gameCover(Game g){
    size_t index=0;
    if(g.media==2){
        while(index<9 && strcmp(g.name,names[index]))index++;
        if(index==9)return NULL;
        index+=sizeof titles/sizeof *titles;
    }else{
        while(index<sizeof titles/sizeof *titles && titles[index].low!=(u32)g.id)index++;
        if(index==sizeof titles/sizeof *titles)return NULL;
    }
    return dexarium_covers+index*116*116;
}
void icon(Game g){
    const u16 *pixels=gameCover(g);
    if(!pixels)return;
    u16 *screen=(u16*)gfxGetFramebuffer(GFX_TOP,GFX_LEFT,NULL,NULL);
    for(int y=0;y<116;y++)for(int x=0;x<116;x++)
        screen[(22+x)*240+239-(68+y)]=pixels[y*116+x];
}


// Retrieve the actual HOME Menu icon from the selected title, never from saves.
bool gameIcon(Game game,u16 pixels[64*64]){
    if(game.media && card().id!=game.id)return false;
    u8 metadata[0x23C0];
    if(game.media==2){
        if(R_FAILED(FSUSER_GetLegacyBannerData(MEDIATYPE_GAME_CARD,0,metadata)))return false;
    }else{
        u32 archive[]={(u32)game.id,game.id>>32,game.media?MEDIATYPE_GAME_CARD:MEDIATYPE_SD,0};
        const u32 file[]={0,0,2,0x6E6F6369,0};
        Handle handle;
        Result result=FSUSER_OpenFileDirectly(&handle,ARCHIVE_SAVEDATA_AND_CONTENT,
            (FS_Path){PATH_BINARY,sizeof archive,archive},(FS_Path){PATH_BINARY,sizeof file,file},FS_OPEN_READ,0);
        if(R_FAILED(result))return false;
        u32 received=0;
        result=FSFILE_Read(handle,&received,0x24C0,metadata,48*48*2);
        FSFILE_Close(handle);
        if(R_FAILED(result) || received!=48*48*2)return false;
    }
    decodeGameIcon(metadata,game.media==2,pixels);
    return true;
}
