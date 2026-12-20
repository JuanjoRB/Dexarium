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
    const char *address,const char *status,bool receiving){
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
    const char *tabs[]={"Games","Connect","Transfer","Copies"};
    for(unsigned i=0;i<4;i++){
        box(i*80,0,80,34,tab==(int)i?theme.teal:theme.ink);
        heading(i*80+6,4,68,tabs[i],.85f,theme.white);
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
            confirm?(receiving?"Receive save":"Send save"):"What would you like to do?";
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
        }else if(!confirm){
            for(int action=0;action<2;action++){
                bool selected=receiving==(action==1);float x=action?164:12;
                u32 selectedBlue=C2D_Color32(18,100,165,255),edge=selected?C2D_Color32(105,195,255,255):theme.muted;
                box(x,73,144,53,edge);box(x+3,76,138,47,selected?selectedBlue:theme.mint);
                text(x+9,82,126,selected?"SELECTED":"",.32f,selected?theme.white:theme.ink);
                // Original pixel arrow: upwards for send, downwards for receive.
                float ay=action?111:102;
                box(x+11,101,3,13,selected?theme.white:theme.ink);
                box(x+8,ay,9,3,selected?theme.white:theme.ink);
                box(x+5,action?108:105,15,3,selected?theme.white:theme.ink);
                text(x+25,100,110,action?"RECEIVE SAVE":"SEND SAVE",.49f,selected?theme.white:theme.ink);
                C2D_Text body;C2D_TextParse(&body,textBuffer,action?"Get a computer copy.\nKeep it here for later.\nYour game stays safe.":"Copy your game save\nto your computer.\nGame stays unchanged.");
                C2D_DrawText(&body,C2D_WithColor|C2D_WordWrap,x,136,0,.4f,.4f,theme.ink,144.0f);
            }
            text(12,182,296,connected?"Connected · A to review your choice":"Connect to Desktop before continuing",.43f,connected?C2D_Color32(0,104,62,255):theme.teal);
        }else{
            text(12,79,296,count>0?games[selection].name:"Select a game first",.5f,theme.ink);
            text(12,102,296,receiving?"Keep the copy on SD. Your game stays unchanged.":"Send a copy. Your game stays unchanged.",.43f,theme.teal);
            hint(12,132,296,"A",!connected?"Connect first":receiving?"Receive save":"Send save",true);
            text(12,174,296,"B Cancel · no game progress will be replaced",.4f,theme.ink);
        }
        if(tab!=2)banner(status);
    }
    box(0,219,320,21,theme.ink);
    text(8,222,304,tab==2?"Left/Right Choose   A Continue   Y Saved copies":"L / R Tabs   X Rescan   SELECT Info   START Exit",.38f,theme.white);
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
bool browserTransfer(int count,const char *stage,size_t completed,size_t total,int result,bool receiving){
    if(!available || !C3D_FrameBegin(C3D_FRAME_SYNCDRAW))return false;
    C2D_Prepare();C2D_TextBufClear(textBuffer);
    C2D_TargetClear(topTarget,theme.paper);C2D_SceneBegin(topTarget);
    box(0,0,400,38,theme.ink);
    heading(16,0,368,"Dexarium Link",.8f,theme.white);
    char info[64];headerInfo(info,sizeof info,count,time(NULL));
    text(16,23,368,info,.37f,theme.mint);
    heading(24,82,352,result>0?(receiving?"Copies staged on SD":"Save received"):result<0?"Transfer failed":receiving?"Receiving SD copy":"Sending your save",1.15f,theme.ink);
    text(24,126,352,result>0?(receiving?"Live game unchanged. Keep recovery files.":"Review the import on Desktop."):
        result<0?"Check the error below before retrying.":receiving?"Creating independent recovery and working copies.":"Keep the game card inserted.",.5f,theme.teal);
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

// Local restore review is separate from pairing/receipt and always starts read-only.
#include "restore_ui.h"
bool browserRestore(Game game,RestoreResult r,const char *transaction,int selected,int count,
                    bool recovery,bool confirming,bool details){
    if(!available || !C3D_FrameBegin(C3D_FRAME_SYNCDRAW))return false;
    C2D_Prepare();C2D_TextBufClear(textBuffer);
    C2D_TargetClear(topTarget,theme.paper);C2D_SceneBegin(topTarget);
    box(0,0,400,38,theme.ink);heading(16,3,368,"Dexarium Link · Restore review",.85f,theme.white);
    heading(20,48,360,silverLayout(game)?"Pokemon Silver · Virtual Console":game.name,1.05f,theme.ink);
    bool liveEnabled=silverLiveEnabled();
    const char *label=r.state==RestoreReady?(liveEnabled?"Ready for review":"Ready · dry run"):r.state==RestoreVerified?"Verified":
        r.state==RestoreWriting?"Restoring":r.state==RestoreRecoveryNeeded?"Recovery needed":r.state==RestoreLocked?"Live writes locked":"Needs attention";
    u32 fill=r.state==RestoreVerified?C2D_Color32(0,104,62,255):r.state==RestoreRecoveryNeeded?C2D_Color32(170,35,28,255):
        r.state==RestoreAttention || r.state==RestoreLocked?C2D_Color32(125,77,0,255):C2D_Color32(26,77,108,255);
    box(20,83,360,31,fill);heading(30,86,340,label,.85f,theme.white);
    C2D_Text parsed;C2D_TextParse(&parsed,textBuffer,r.message);
    C2D_DrawText(&parsed,C2D_WithColor|C2D_WordWrap,20,129,0,.47f,.47f,theme.ink,360.0f);
    text(20,207,360,liveEnabled?"Live replacement requires your separate confirmation.":"Live restore and recovery are disabled in this build.",.43f,theme.teal);
    C2D_TargetClear(bottomTarget,theme.paper);C2D_SceneBegin(bottomTarget);
    heading(12,6,296,recovery?"Review recovery backup":"Review working copy",.9f,theme.ink);
    char line[90];snprintf(line,sizeof line,"Copy %d / %d · %.8s",count?selected+1:0,count,transaction);
    text(12,39,296,line,.43f,theme.teal);
    if(details){
        char code[80];snprintf(code,sizeof code,"%s · 0x%08lX",r.step,(unsigned long)(u32)r.code);
        text(12,66,296,code,.4f,theme.ink);
        text(12,88,296,"0004000000172700 · Installed · /sav.dat",.38f,theme.ink);
        text(12,109,296,"32784 bytes · Includes 16-byte clock suffix",.39f,theme.ink);
        text(12,132,296,"Keep recovery/, staged/ and transactions/.",.4f,theme.teal);
    }else if(confirming){
        text(12,65,296,liveEnabled?"This REPLACES LIVE Pokemon Silver progress.":"Future restore replaces LIVE Silver progress.",.43f,theme.ink);
        text(12,90,296,"The verified original stays in recovery/ on SD.",.42f,theme.teal);
        text(12,115,296,liveEnabled?"A confirms replacement. B cancels. No atomic rollback.":"Today: confirm a DRY RUN. No live writes.",.42f,theme.ink);
    }else{
        text(12,65,296,"Up / Down: choose a staged transaction",.43f,theme.ink);
        text(12,90,296,recovery?"Recovery is separate; never applied automatically.":"Checks working copy, backup and current save.",.41f,theme.teal);
        text(12,115,296,"Export a separate backup to your computer first.",.4f,theme.teal);
    }
    if(liveEnabled && confirming && r.state==RestoreReady){
        box(12,153,296,35,C2D_Color32(170,35,28,255));
        text(22,163,276,recovery?"A  Replace progress with recovery copy":"A  Replace live progress",.47f,theme.white);
    }else hint(12,153,296,"A",r.state!=RestoreReady?"Recheck files":liveEnabled?"Review live replacement":confirming?"Confirm dry run":"Review dry run",r.state==RestoreReady);
    text(12,197,296,"B Back   X Details   Y Working / Recovery",.4f,theme.ink);
    C3D_FrameEnd(0);C3D_FrameSync();return true;
}

#include "copy_ui.h"
bool browserCopies(const SavedCopy *entries,int count,int selected,int action,bool actions,bool advanced,bool deleting,const char *notice){
    if(!available || !C3D_FrameBegin(C3D_FRAME_SYNCDRAW))return false;
    C2D_Prepare();C2D_TextBufClear(textBuffer);C2D_TargetClear(topTarget,theme.paper);C2D_SceneBegin(topTarget);
    box(0,0,400,36,theme.ink);heading(16,3,368,"Saved copies",.95f,theme.white);
    const SavedCopy *c=count>0?&entries[selected]:NULL;
    heading(16,48,368,c?c->game:"Your saved copies",1.1f,theme.ink);
    if(c){
        char date[48];copyDate(c->received,date,sizeof date);
        u32 fill=c->uncertain || !c->recovery?C2D_Color32(170,35,28,255):C2D_Color32(26,77,108,255);
        box(16,83,368,28,fill);text(24,89,352,copyStatus(c),.45f,theme.white);
        text(16,121,368,*c->name?c->name:*c->trainer?c->trainer:"Trainer unavailable",.53f,theme.ink);
        text(16,146,368,date,.46f,theme.teal);
        text(16,170,368,c->fromDesktop?"Source: Dexarium Desktop":"Source unavailable",.45f,theme.teal);
        text(16,198,368,c->recovery?"Recovery copy checked · live restoration unavailable":"Recovery needs attention · keep all files",.42f,theme.ink);
    }else{
        text(16,94,368,"Receive a save from Desktop to keep it here.",.48f,theme.ink);
        text(16,127,368,"Your game's current save will stay unchanged.",.46f,theme.teal);
    }
    C2D_TargetClear(bottomTarget,theme.paper);C2D_SceneBegin(bottomTarget);
    heading(12,4,296,advanced?"Copy details":deleting?"Delete received copy?":actions?"Choose an action":"Copies grouped by game",.85f,theme.ink);
    if(deleting){
        C2D_Text p;C2D_TextParse(&p,textBuffer,"This permanently removes the received copy. Its recovery backup and history stay protected. Your live game is unchanged.");
        C2D_DrawText(&p,C2D_WithColor|C2D_WordWrap,12,49,0,.46f,.46f,theme.ink,296.0f);
        box(12,153,296,35,C2D_Color32(170,35,28,255));text(22,163,276,"A Confirm delete     B Cancel",.47f,theme.white);
    }else if(advanced && c){
        char line[96];snprintf(line,sizeof line,"Title %016llX · %u bytes",(unsigned long long)c->title,(unsigned)c->size);
        text(12,45,296,line,.4f,theme.ink);text(12,68,296,c->id,.4f,theme.teal);
        text(12,91,296,!c->hasInfo?"Earlier console history is unavailable":c->originKnown?"Compared with a known console original":"Earlier console history is unknown",.42f,theme.ink);
        text(12,115,296,c->removed?"Received copy: deleted; history retained":c->working?"Received copy: verified":"Received copy: unavailable",.44f,theme.ink);
        text(12,139,296,c->recovery?"Recovery backup: verified":"Recovery backup: unavailable",.44f,theme.ink);
        text(12,163,296,"Y Silver recovery review (read-only)",.42f,theme.teal);
    }else if(actions && c){
        const char *labels[]={"View details","Restore unavailable","Keep a named copy","View recovery backups","Delete received copy"};
        for(int i=0;i<5;i++){
            bool enabled=copyActionAllowed(c,i);u32 fill=!enabled?C2D_Color32(223,226,229,255):i==action?(i==4?C2D_Color32(170,35,28,255):C2D_Color32(18,100,165,255)):theme.mint;
            box(12,39+i*26,296,23,fill);text(20,42+i*26,280,labels[i],.44f,enabled && i==action?theme.white:theme.ink);
        }
    }else if(c){
        int first=selected/3*3;
        char page[64];snprintf(page,sizeof page,"Copy %d of %d%s%s",selected+1,count,first>0?" · More above":"",first+3<count?" · More below":"");
        text(12,27,296,page,.34f,theme.teal);
        for(int i=first;i<count && i<first+3;i++){
            float y=42+(i-first)*39;bool chosen=i==selected;
            box(12,y,296,35,chosen?C2D_Color32(18,100,165,255):theme.mint);
            char line[96];snprintf(line,sizeof line,"%s%s · %s",chosen?"> ":"",entries[i].game,*entries[i].name?entries[i].name:*entries[i].trainer?entries[i].trainer:"Saved copy");
            text(20,y+3,280,line,.45f,chosen?theme.white:theme.ink);
            text(20,y+20,280,copyStatus(&entries[i]),.35f,chosen?theme.white:theme.teal);
        }
        hint(12,166,296,"A","Open selected copy",true);
    }
    if(notice && *notice)text(12,205,296,notice,.37f,theme.teal);
    box(0,222,320,18,theme.ink);text(8,224,304,"Up/Down Choose   A Continue   B Back   X Details",.35f,theme.white);
    C3D_FrameEnd(0);C3D_FrameSync();return true;
}

bool browserReceived(Game game,int choice,const char *notice){
    if(!available || !C3D_FrameBegin(C3D_FRAME_SYNCDRAW))return false;
    C2D_Prepare();C2D_TextBufClear(textBuffer);C2D_TargetClear(topTarget,theme.paper);C2D_SceneBegin(topTarget);
    box(0,0,400,38,theme.ink);heading(16,4,368,"Dexarium Link",.9f,theme.white);
    box(16,61,368,41,C2D_Color32(0,104,62,255));heading(26,69,348,"Save received successfully",1,theme.white);
    heading(16,118,368,game.name,1.2f,theme.ink);
    text(16,156,368,"Your copy arrived safely and was checked.",.49f,theme.ink);
    text(16,183,368,"Your live game stays unchanged. Keep the copy for later.",.43f,theme.teal);
    C2D_TargetClear(bottomTarget,theme.paper);C2D_SceneBegin(bottomTarget);
    heading(12,8,296,"What would you like to do next?",.85f,theme.ink);
    const char *labels[]={"Restore unavailable","Keep for later","View saved copies"};
    for(int i=0;i<3;i++){
        bool selected=i==choice && i!=0;u32 fill=i==0?C2D_Color32(223,226,229,255):selected?C2D_Color32(18,100,165,255):theme.mint;
        box(12,48+i*41,296,35,fill);char line[64];snprintf(line,sizeof line,"%s%s",selected?"> ":"",labels[i]);text(22,57+i*41,276,line,.52f,selected?theme.white:theme.ink);
    }
    text(12,180,296,"Direct restoration is not tested for this game.",.4f,theme.teal);
    if(notice && *notice)text(12,202,296,notice,.34f,theme.ink);
    box(0,222,320,18,theme.ink);text(8,224,304,"Up/Down Choose   A Continue   B Done",.39f,theme.white);
    C3D_FrameEnd(0);C3D_FrameSync();return true;
}
