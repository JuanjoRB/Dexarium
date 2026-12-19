#include "ui_gpu.h"
#include "texture_layout.h"
#include "render_format.h"
#include "theme.h"
#include "ui_state.h"
#include "build/gpu-covers.h"
#include <citro2d.h>
#include <math.h>
#include <stdio.h>
#include <string.h>

typedef struct {u32 paper,ink,teal,coral,mint,white,muted;} Theme;
static Theme theme;
static C3D_RenderTarget *topTarget,*bottomTarget;
static C2D_TextBuf textBuffer;
static C2D_SpriteSheet coverSheets[3];
static C3D_Tex iconTexture,previewTexture;
static bool previewCreated;
extern const u16 dexarium_covers[];
extern const unsigned char dexarium_gpu_covers[];
static const u16 *cachedCovers[3];
static bool available,c3dStarted,c2dStarted;
static bool iconCreated,iconAvailable;
static u64 iconTitle;
static u8 iconMedia=255;
static u16 uploadPixels[64*64];
static Tex3DS_SubTexture iconSub={64,64,0,1,1,0};

static void box(float x,float y,float w,float h,u32 color){
    C2D_DrawRectSolid(x,y,0,w,h,color);
}
static void text(float x,float y,float width,const char *value,float size,u32 color){
    C2D_Text parsed;
    C2D_TextParse(&parsed,textBuffer,value);
    C2D_TextOptimize(&parsed);
    float measured;
    C2D_TextGetDimensions(&parsed,size,size,&measured,NULL);
    if(measured>width && measured>0)size*=width/measured;
    C2D_DrawText(&parsed,C2D_WithColor,x,y,0,size,size,color);
}
static void heading(float x,float y,float width,const char *value,float scale,u32 color){
    // Use the console's font for reliable glyph layout and accented title names.
    text(x,y+3,width,value,.7f*scale,color);
}
static u32 palette(u16 value){
    return C2D_Color32(((value>>11)&31)*255/31,((value>>5)&63)*255/63,(value&31)*255/31,255);
}
static void prepareCover(unsigned slot,Game game){
    const u16 *pixels=gameCover(game);
    if(!pixels || cachedCovers[slot]==pixels)return;
    unsigned index=(pixels-dexarium_covers)/CoverPixels;
    if(index>=CoverCount)return;
    if(coverSheets[slot])C2D_SpriteSheetFree(coverSheets[slot]);
    coverSheets[slot]=C2D_SpriteSheetLoadFromMem(
        dexarium_gpu_covers+packedCovers[index].offset,packedCovers[index].size);
    cachedCovers[slot]=pixels;
}
static void prepareIcon(Game game){
    if(iconTitle==game.id && iconMedia==game.media)return;
    iconTitle=game.id;iconMedia=game.media;
    iconAvailable=gameIcon(game,uploadPixels);
    if(iconAvailable){
        u32 *tiled=iconTexture.data;
        for(unsigned y=0;y<64;y++)for(unsigned x=0;x<64;x++){
            u16 value=uploadPixels[y*64+x];
            u32 r=((value>>11)&31)*255/31,g=((value>>5)&63)*255/63,b=(value&31)*255/31;
            tiled[textureOffset(x,y,64)]=(r<<24)|(g<<16)|(b<<8)|255;
        }
        C3D_TexFlush(&iconTexture);
    }
}
static void hint(float x,float y,float width,const char *key,const char *caption,bool primary){
    box(x,y,width,35,primary?theme.teal:theme.mint);
    box(x+8,y+8,20,19,theme.ink);
    text(x+12,y+8,14,key,.45f,theme.white);
    text(x+36,y+8,width-44,caption,.48f,primary?theme.white:theme.ink);
}
static void banner(const char *status){
    box(8,185,304,32,theme.mint);
    C2D_Text parsed;
    C2D_TextParse(&parsed,textBuffer,status);
    C2D_DrawText(&parsed,C2D_WithColor|C2D_WordWrap,16,188,0,.42f,.42f,theme.ink,288.0f);
}
static bool cover(unsigned slot,Game game,float x,float y,float scale){
    const u16 *pixels=gameCover(game);
    if(!pixels || !coverSheets[slot]){
        text(x+4,y+28,104,"Artwork unavailable",.4f,theme.ink);
        return false;
    }
    C2D_DrawImageAt(C2D_SpriteSheetGetImage(coverSheets[slot],0),x,y,0,NULL,scale,scale);
    return true;
}
static void tile(unsigned texture,Game game,float x,float y,bool selected){
    float side=selected?116:72;
    box(x-4,y-4,side+8,side+8,selected?theme.teal:theme.muted);
    box(x-2,y-2,side+4,side+4,theme.white);
    cover(texture,game,x,y,side/116);
}
static C3D_RenderTarget *screenTarget(gfxScreen_t screen){
    // C2D_CreateScreenTarget hardcodes RGB8 output. The existing CPU renderer
    // uses RGB565 LCD buffers, so create targets with an explicit transfer.
    C3D_RenderTarget *target=C3D_RenderTargetCreate(240,screen==GFX_TOP?400:320,
        GPU_RB_RGBA8,GPU_RB_DEPTH16);
    if(target)C3D_RenderTargetSetOutput(target,screen,GFX_LEFT,LINK_TRANSFER_FLAGS);
    return target;
}
bool browserInit(void){
    theme=(Theme){palette(LinkPaper),palette(LinkInk),palette(LinkTeal),palette(LinkCoral),
        palette(LinkMint),palette(LinkWhite),palette(LinkMint)};
    if(gfxGetScreenFormat(GFX_TOP)!=LINK_LCD_FORMAT ||
       gfxGetScreenFormat(GFX_BOTTOM)!=LINK_LCD_FORMAT ||
       gspGetBytesPerPixel(LINK_LCD_FORMAT)!=sizeof(u16))return false;
    if(!(c3dStarted=C3D_Init(C3D_DEFAULT_CMDBUF_SIZE)))return false;
    if(!(c2dStarted=C2D_Init(1024)))goto failed;
    topTarget=screenTarget(GFX_TOP);
    bottomTarget=screenTarget(GFX_BOTTOM);
    textBuffer=C2D_TextBufNew(1024);
    if(!topTarget || !bottomTarget || !textBuffer)goto failed;
    if(!C3D_TexInit(&iconTexture,64,64,GPU_RGBA8))goto failed;
    iconCreated=true;
    C3D_TexSetFilter(&iconTexture,GPU_NEAREST,GPU_NEAREST);
    available=true;
    return true;
failed:
    browserExit();
    return false;
}
void browserExit(void){
    // Shutdown can follow HOME closure with VBlank callbacks disabled.
    // Every submitted browser frame is synchronized on return; C3D_Fini
    // drains its render queue without waiting for new VBlank counters.
    if(iconCreated)C3D_TexDelete(&iconTexture);
    if(previewCreated)C3D_TexDelete(&previewTexture);
    previewCreated=false;
    iconMedia=255;iconAvailable=false;
    for(unsigned i=0;i<3;i++)if(coverSheets[i]){
        C2D_SpriteSheetFree(coverSheets[i]);coverSheets[i]=NULL;
    }
    if(textBuffer)C2D_TextBufDelete(textBuffer);
    if(topTarget)C3D_RenderTargetDelete(topTarget);
    if(bottomTarget)C3D_RenderTargetDelete(bottomTarget);
    if(c2dStarted)C2D_Fini();
    if(c3dStarted)C3D_Fini();
    available=c3dStarted=c2dStarted=iconCreated=false;
    topTarget=bottomTarget=NULL;textBuffer=NULL;
    memset(cachedCovers,0,sizeof cachedCovers);
}
bool browserDraw(int count,int selection,bool connected,int tab,bool confirm,bool about,
    const char *address,const char *status){
    if(!available)return false;
    // Uploads complete before any draw commands sample the textures.
    if(count>0){
        if(count>1)prepareCover(0,games[(selection+count-1)%count]);
        prepareCover(1,games[selection]);
        if(count>1)prepareCover(2,games[(selection+1)%count]);
        prepareIcon(games[selection]);
    }
    if(!C3D_FrameBegin(C3D_FRAME_SYNCDRAW))return false;
    C2D_Prepare();
    C2D_TextBufClear(textBuffer);
    C2D_TargetClear(topTarget,theme.paper);
    C2D_SceneBegin(topTarget);
    box(0,0,400,38,theme.ink);
    box(13,9,21,21,theme.mint);box(16,12,15,7,theme.coral);box(19,22,9,3,theme.ink);
    heading(44,0,230,"Dexarium Link",.8f,theme.white);
    char info[64];headerInfo(info,sizeof info,count,time(NULL));
    text(44,23,330,info,.37f,theme.mint);
    text(302,12,90,connected?"Connected":"Offline",.42f,connected?theme.mint:theme.white);
    if(count>0){
        if(count>1)tile(0,games[(selection+count-1)%count],18,78,false);
        tile(1,games[selection],142,55,true);
        if(count>1)tile(2,games[(selection+1)%count],310,78,false);
        heading(24,181,296,games[selection].name,1.1f,theme.ink);
        if(iconAvailable)C2D_DrawImageAt((C2D_Image){&iconTexture,&iconSub},332,179,0,NULL,.75f,.75f);
        char detail[64];
        snprintf(detail,sizeof detail,"%s   ·   %d / %d",
            games[selection].media==0?"Installed title":games[selection].media==1?"3DS game card":"DS game card",selection+1,count);
        text(24,217,352,detail,.45f,theme.teal);
    }else{
        heading(24,90,350,count<0?"Title access unavailable":"Your game library",1.4f,theme.ink);
        text(24,135,352,"Insert a supported game card, then press X.",.5f,theme.teal);
    }
    C2D_TargetClear(bottomTarget,theme.paper);
    C2D_SceneBegin(bottomTarget);
    const char *tabs[]={"Games","Connect","Send"};
    for(unsigned i=0;i<3;i++){
        box(i*106,0,106,34,tab==(int)i?theme.teal:theme.ink);
        heading(i*106+15,4,85,tabs[i],1,theme.white);
    }
    if(about){
        heading(12,42,296,"About Dexarium Link",1,theme.ink);
        text(12,76,296,"Read-only save preservation",.48f,theme.teal);
        text(12,103,296,"Checkpoint / TWLSaveTool backend",.44f,theme.ink);
        text(12,124,296,"B. Giordano, FlagBrew and TuxSH",.43f,theme.ink);
        hint(12,151,296,"B","Back",true);
    }else{
        const char *name=tab==0?(count>0?games[selection].name:"No games found"):
            tab==1?(connected?"Desktop paired":"Pair with Desktop"):
            confirm?"Confirm transfer":"Send a save";
        heading(12,42,296,name,1,theme.ink);
        if(tab==0){
            text(12,79,296,"Choose the game to send.",.5f,theme.teal);
            hint(12,99,144,"<","Previous",false);
            hint(164,99,144,">","Next",false);
            hint(12,146,296,"A",connected?"Review transfer":"Connect to Desktop",true);
        }else if(tab==1){
            text(12,79,296,connected?address:"Open Devices on Desktop.",.5f,theme.teal);
            hint(12,99,296,"A",connected?"Continue to transfer":"Scan pairing QR",true);
            if(!connected){
                hint(12,146,144,"X","Find desktop",false);
                hint(164,146,144,"Y","Enter IP",false);
            }
        }else{
            text(12,79,296,count>0?games[selection].name:"Select a game first",.5f,theme.teal);
            hint(12,99,296,"A",!connected?"Connect first":confirm?"Send encrypted copy":"Review transfer",true);
            hint(12,146,296,"B",confirm?"Cancel":"Browse games",false);
        }
        banner(status);
    }
    box(0,219,320,21,theme.ink);
    text(8,222,304,"L / R Tabs   X Rescan   SELECT Info   START Exit",.38f,theme.white);
    C3D_FrameEnd(0);
    // Finish transfers before any existing CPU-rendered screen or camera starts.
    C3D_FrameSync();
    return true;
}


// Camera capture/decoding stays in scanner.c. Only this presentation callback
// converts its completed RGB565 snapshot to the common GPU style.
bool browserCamera(int count,const u16 *pixels,const char *stage,unsigned pulse){
    if(!available)return false;
    if(pixels){
        if(!previewCreated){
            if(!C3D_TexInit(&previewTexture,512,256,GPU_RGBA8))return false;
            previewCreated=true;
            C3D_TexSetFilter(&previewTexture,GPU_NEAREST,GPU_NEAREST);
            memset(previewTexture.data,0,512*256*4);
        }
        u32 *output=previewTexture.data;
        for(unsigned y=0;y<240;y++)for(unsigned x=0;x<320;x++){
            u16 value=pixels[y*320+x];
            u32 r=((value>>11)&31)*255/31,g=((value>>5)&63)*255/63,b=(value&31)*255/31;
            output[textureOffset(x,y,512)]=(r<<24)|(g<<16)|(b<<8)|255;
        }
        C3D_TexFlush(&previewTexture);
    }
    if(!C3D_FrameBegin(C3D_FRAME_SYNCDRAW))return false;
    C2D_Prepare();C2D_TextBufClear(textBuffer);
    C2D_TargetClear(topTarget,theme.paper);
    C2D_SceneBegin(topTarget);
    box(0,0,400,38,theme.ink);
    heading(16,0,360,"Dexarium Link",.8f,theme.white);
    char info[64];headerInfo(info,sizeof info,count,time(NULL));
    text(16,23,368,info,.37f,theme.mint);
    if(pixels){
        static const Tex3DS_SubTexture sub={320,240,0,1,320.0f/512,16.0f/256};
        C2D_DrawImageAt((C2D_Image){&previewTexture,&sub},72,42,0,NULL,.8f,.8f);
    }else heading(30,105,340,"Starting camera",1.2f,theme.ink);
    C2D_TargetClear(bottomTarget,theme.paper);
    C2D_SceneBegin(bottomTarget);
    box(0,0,320,34,theme.ink);
    heading(16,3,288,"Connect",1,theme.white);
    heading(12,47,296,"Scan desktop QR",1,theme.ink);
    text(12,83,296,"Point the outer camera at Devices.",.48f,theme.teal);
    text(12,112,296,stage,.46f,theme.ink);
    box(12+(pulse%12)*8,137,8,3,theme.teal);
    hint(12,160,296,"B","Cancel scanning",true);
    box(0,219,320,21,theme.ink);
    text(12,222,296,"B Cancel",.4f,theme.white);
    C3D_FrameEnd(0);C3D_FrameSync();
    return true;
}

// result is zero while busy, positive for a verified receipt, negative for error.
bool browserTransfer(int count,const char *stage,size_t completed,size_t total,int result){
    if(!available || !C3D_FrameBegin(C3D_FRAME_SYNCDRAW))return false;
    C2D_Prepare();C2D_TextBufClear(textBuffer);
    C2D_TargetClear(topTarget,theme.paper);C2D_SceneBegin(topTarget);
    box(0,0,400,38,theme.ink);
    heading(16,0,368,"Dexarium Link",.8f,theme.white);
    char info[64];headerInfo(info,sizeof info,count,time(NULL));
    text(16,23,368,info,.37f,theme.mint);
    heading(24,82,352,result>0?"Save received":result<0?"Transfer failed":"Sending your save",1.15f,theme.ink);
    text(24,126,352,result>0?"Review the import on Desktop.":
        result<0?"Check the error below before retrying.":"Keep the game card inserted.",.5f,theme.teal);
    C2D_TargetClear(bottomTarget,theme.paper);C2D_SceneBegin(bottomTarget);
    box(0,0,320,34,theme.ink);
    heading(12,4,296,"Transfer",1,theme.white);
    if(result){
        u32 fill=result>0?C2D_Color32(0,104,62,255):C2D_Color32(180,42,30,255);
        box(12,56,296,86,fill);
        heading(24,65,272,result>0?"Copy verified":"Could not verify copy",.9f,theme.white);
        C2D_Text parsed;C2D_TextParse(&parsed,textBuffer,stage);
        C2D_DrawText(&parsed,C2D_WithColor|C2D_WordWrap,24,99,0,.45f,.45f,theme.white,272.0f);
        hint(12,160,296,"A","Continue",true);
    }else{
        heading(12,60,296,stage,.85f,theme.ink);
        box(12,106,296,16,theme.mint);
        if(total){
            float fraction=completed>=total?1.0f:completed/(float)total;
            box(12,106,296*fraction,16,theme.teal);
            char bytes[64];snprintf(bytes,sizeof bytes,"%u / %u bytes",(unsigned)completed,(unsigned)total);
            text(12,135,296,bytes,.45f,theme.ink);
        }else{
            box(12+(osGetTime()/100%26)*10,106,36,16,theme.teal);
        }
        text(12,177,296,"Please wait...",.5f,theme.teal);
    }
    C3D_FrameEnd(0);C3D_FrameSync();return true;
}
