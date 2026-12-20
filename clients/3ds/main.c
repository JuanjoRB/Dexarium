#include "network.h"
#include "lifecycle.h"
#include "ui_state.h"
#include "ui_gpu.h"
#include "render_format.h"
#include "theme.h"
#include "restore_ui.h"
#include "copy_ui.h"
#include <malloc.h>
#include <stdio.h>
#include <string.h>
#include "displayfont.h"

static PrintConsole top,bottom;
static int count,indexGame;
static int receiveChoice=1;
static bool transferAdvanced;
static bool copiesVisible,restoreVisible,receivedVisible;
static const char *transferDetails="";
static bool confirm,about,showingResult,transferVerified,receivingReturn;
static bool browsingCopies,copyActions,copyAdvanced,copyDeleting;
static int copyCount,copyIndex,copyAction;
static SavedCopy *savedCopies;
static const char *copyNotice="";
static Game restoreGame;
static void refreshCopies(void){
    if(!savedCopies)savedCopies=calloc(COPY_LIMIT,sizeof *savedCopies);
    copyCount=savedCopies?copyList(RESTORE_ROOT,savedCopies):-1;
    if(copyCount<0){copyCount=0;copyNotice="Some files need review. Nothing was deleted.";}
    if(copyIndex>=copyCount)copyIndex=copyCount?copyCount-1:0;
}
static bool reviewingRestore,restoreDetails,restoreConfirm,restoreRecovery;
static int restoreCount,restoreIndex;
static char restoreIds[RESTORE_LIMIT][33];
static RestorePlan *restorePlan;
static RestoreResult restoreResult;
static void reviewRestore(Game game){
    restoreConfirm=false;
    if(!restorePlan)restorePlan=calloc(1,sizeof *restorePlan);
    if(!restorePlan){restoreResult=(RestoreResult){RestoreAttention,"Not enough memory to verify recovery safely.","allocation",0,false};return;}
    restoreResult=restoreCount>0?restoreInspect(restorePlan,game,RESTORE_ROOT,restoreIds[restoreIndex],restoreRecovery):
        (RestoreResult){RestoreAttention,restoreCount<0?"Could not list staged copies. Keep all files and review SD storage.":"No staged copies found. Receive a Silver working copy first.","transaction selection",0,false};
}
enum Section { Library, Connection, Transfer, Copies };
static enum Section section=Library;
u32 __stacksize__=128*1024;

enum {Paper=LinkPaper, Ink=LinkInk, Teal=LinkTeal, Coral=LinkCoral, Mint=LinkMint, White=LinkWhite};
static void rect(PrintConsole *surface,int x,int y,int w,int h,u16 color){
    int width=surface==&top?400:320;
    if(x<0 || y<0 || x>=width || y>=240)return;
    if(w>width-x)w=width-x;
    if(h>240-y)h=240-y;
    for(int col=x;col<x+w;col++)
        for(int row=y;row<y+h;row++)
            surface->frameBuffer[col*240+239-row]=color;
}
static void label(PrintConsole *surface,int x,int y,const char *text,int scale,u16 color){
    int width=surface==&top?400:320;
    for(;*text && x+8*scale<=width;text++,x+=8*scale){
        unsigned char c=*text;
        if(c>=surface->font.numChars)continue;
        const u8 *glyph=surface->font.gfx+8*(c-surface->font.asciiOffset);
        for(int row=0;row<8;row++)for(int col=0;col<8;col++)
            if(glyph[row]&(0x80>>col))rect(surface,x+col*scale,y+row*scale,scale,scale,color);
    }
}
static void title(PrintConsole *surface,int x,int y,const char *text,int scale,u16 color){
    for(;*text;text++){
        unsigned char c=*text;
        if(c<32 || c>126)continue;
        int index=c-32;
        for(int row=0;row<24;row++)for(unsigned col=0;col<displayFont[index].width;col++)
            if(displayFont[index].rows[row]&(1u<<col))rect(surface,x+col*scale,y+row*scale,scale,scale,color);
        x+=displayFont[index].width*scale;
    }
}
static void transferFallback(const char *stage,size_t completed,size_t total,int result){
    top.frameBuffer=(u16*)gfxGetFramebuffer(GFX_TOP,GFX_LEFT,NULL,NULL);
    bottom.frameBuffer=(u16*)gfxGetFramebuffer(GFX_BOTTOM,GFX_LEFT,NULL,NULL);
    rect(&top,0,0,400,240,Paper);rect(&bottom,0,0,320,240,Paper);
    title(&top,24,80,result>0?(receivingReturn?"Copies staged on SD":"Save received"):result<0?"Transfer failed":receivingReturn?"Receiving SD copy":"Sending save",1,Ink);
    u16 fill=result>0?0x0347:result<0?0xb143:Mint;
    rect(&bottom,12,56,296,86,fill);
    char line[38]={0};strncpy(line,stage,37);
    label(&bottom,18,70,line,1,result?White:Ink);
    if(strlen(stage)>37)label(&bottom,18,88,stage+37,1,result?White:Ink);
    if(!result){
        rect(&bottom,12,146,296,16,Mint);
        if(total)rect(&bottom,12,146,(int)(296*(completed/(double)total)),16,Teal);
        label(&bottom,18,180,"Please wait...",1,Ink);
    }else label(&bottom,18,175,browsingCopies || reviewingRestore?"B  Back":"A  Continue",1,Ink);
    gfxFlushBuffers();gfxSwapBuffers();gspWaitForVBlank();
}
static void action(int x,int y,int width,char key,const char *name,bool primary){
    u16 fill=primary?Teal:Mint;
    rect(&bottom,x,y,width,35,fill);
    rect(&bottom,x+8,y+9,18,18,Ink);
    char cap[]={key,0};
    label(&bottom,x+13,y+14,cap,1,White);
    title(&bottom,x+34,y+4,name,1,primary?White:Ink);
}
static void draw(const char *status){
    if(browsingCopies && !reviewingRestore){
        copiesVisible=browserCopies(savedCopies,copyCount,copyIndex,copyAction,copyActions,copyAdvanced,copyDeleting,copyNotice);
        if(copiesVisible)return;
        transferFallback("Saved copies could not render. Your game is unchanged.",0,0,-1);return;
    }
    if(reviewingRestore){
        restoreVisible=browserRestore(restoreGame,restoreResult,restoreCount>0?restoreIds[restoreIndex]:"none",restoreIndex,restoreCount>0?restoreCount:0,
            restoreRecovery,restoreConfirm,restoreDetails);
        if(restoreVisible)return;
        transferFallback("Restore review could not render. Live writes remain disabled.",0,0,-1);return;
    }
    if(showingResult && receivingReturn && transferVerified){
        receivedVisible=browserReceived(games[indexGame],receiveChoice,status);
        if(receivedVisible)return;
    }
    if(showingResult){
        int result=transferVerified?1:-1;
        if(!browserTransfer(count,transferAdvanced?transferDetails:status,0,0,result,receivingReturn))transferFallback(status,0,0,result);
        return;
    }
    if(browserDraw(count,indexGame,paired,section,confirm,about,address,status,receivingReturn))return;
    top.frameBuffer=(u16*)gfxGetFramebuffer(GFX_TOP,GFX_LEFT,NULL,NULL);
    bottom.frameBuffer=(u16*)gfxGetFramebuffer(GFX_BOTTOM,GFX_LEFT,NULL,NULL);
    rect(&top,0,0,400,240,Paper);
    rect(&top,0,0,400,38,Ink);
    rect(&top,13,9,21,21,Mint);
    rect(&top,16,12,15,7,Coral);
    rect(&top,19,22,9,3,Ink);
    title(&top,44,0,"Dexarium Link",1,White);
    char info[64];headerInfo(info,sizeof info,count,time(NULL));
    label(&top,44,28,info,1,Mint);
    label(&top,303,16,paired?"CONNECTED":"OFFLINE",1,paired?Mint:White);
    if(count>0){
        Game g=games[indexGame];
        rect(&top,17,62,126,128,Ink);
        rect(&top,20,65,120,122,Mint);
        icon(g);
        label(&top,158,71,"POKEMON",1,Teal);
        title(&top,156,91,g.name,2,Ink);
        label(&top,158,151,g.media==0?"Installed title":g.media==1?"3DS game card":"DS game card",1,Teal);
        char number[24];snprintf(number,sizeof number,"%d / %d",indexGame+1,count);
        rect(&top,16,201,368,2,Mint);
        label(&top,17,217,"<  Browse games  >",1,Ink);label(&top,308,217,number,1,Ink);
    }else title(&top,22,92,count<0?"Title access unavailable":"Insert a supported game",1,Ink);
    rect(&bottom,0,0,320,240,Paper);
    if(about){
        title(&bottom,12,12,"About Dexarium Link",1,Ink);
        label(&bottom,12,59,"Read-only 3DS save sender",1,Teal);
        label(&bottom,12,92,"Checkpoint / TWLSaveTool",1,Ink);
        label(&bottom,12,110,"B. Giordano, FlagBrew and TuxSH",1,Ink);
        action(12,151,296,'B',"Back",true);
    }else{
        const char *tabs[]={"Games","Connect","Transfer","Copies"};
        for(int i=0;i<4;i++){
            int x=i*80;
            rect(&bottom,x,0,80,34,section==(enum Section)i?Teal:Ink);
            title(&bottom,x+6,4,tabs[i],1,White);
        }
        const char *heading=section==Library?(count>0?games[indexGame].name:"No games found"):
            section==Connection?(paired?"Desktop paired":"Pair with Desktop"):receivingReturn?(confirm?"Confirm SD staging":"Receive SD copy"):confirm?"Confirm transfer":"Send a save";
        title(&bottom,12,42,heading,1,Ink);
        if(section==Library){
            label(&bottom,12,79,"Choose the game to send.",1,Teal);
            action(12,99,144,'<',"Previous",false);
            action(164,99,144,'>',"Next",false);
            action(12,146,296,'A',paired?"Review transfer":"Connect to Desktop",true);
        }else if(section==Connection){
            label(&bottom,12,79,paired?address:"Open Devices on Desktop.",1,Teal);
            action(12,99,296,'A',paired?"Continue to transfer":"Scan pairing QR",true);
            if(!paired){
                action(12,146,144,'X',"Find desktop",false);
                action(164,146,144,'Y',"Enter IP",false);
            }
        }else{
            label(&bottom,12,79,receivingReturn?"SD only. Live game stays unchanged.":count>0?games[indexGame].name:"Select a game first",1,Teal);
            action(12,99,296,'A',!paired?"Connect first":confirm?(receivingReturn?"Stage with recovery copy":"Send encrypted copy"):"Review transfer",true);
            action(12,146,296,'B',confirm?"Cancel":"Browse games",false);
        }
        rect(&bottom,8,185,304,32,Coral);
        char line[38]={0};
        strncpy(line,status,37);
        label(&bottom,12,192,line,1,Ink);
        if(strlen(status)>37)label(&bottom,12,204,status+37,1,Ink);
        rect(&bottom,0,219,320,21,Ink);
        label(&bottom,8,225,section==Transfer?"L/R Tabs  X Send/Receive  START Exit":"L/R Tabs  X Scan  SELECT Info  START",1,White);
    }
    gfxFlushBuffers();
    gfxSwapBuffers();
    gspWaitForVBlank();
}
void drawCamera(const u16 *pixels,const char *stage,unsigned pulse){
    if(browserCamera(count,pixels,stage,pulse))return;
    top.frameBuffer=(u16*)gfxGetFramebuffer(GFX_TOP,GFX_LEFT,NULL,NULL);
    bottom.frameBuffer=(u16*)gfxGetFramebuffer(GFX_BOTTOM,GFX_LEFT,NULL,NULL);
    rect(&top,0,0,400,240,Ink);
    if(pixels){
        for(int y=0;y<240;y++)for(int x=0;x<320;x++)
            top.frameBuffer[(40+x)*240+239-y]=pixels[y*320+x];
    }else title(&top,80,98,"Starting camera",2,White);
    rect(&bottom,0,0,320,240,Paper);
    title(&bottom,16,24,"Scan desktop QR",2,Ink);
    label(&bottom,16,89,"Point the outer camera at Devices.",1,Teal);
    label(&bottom,16,118,stage,1,Ink);
    rect(&bottom,16+(pulse%12)*8,139,8,4,Teal);
    label(&bottom,16,202,"B  Cancel",1,Ink);
    gfxFlushBuffers();
    gfxSwapBuffers();
    gspWaitForVBlank();
}
void sendProgress(const char *stage,size_t completed,size_t total){
    if(aptShouldClose())return;
    if(browserTransfer(count,stage,completed,total,0,receivingReturn))return;
    // Allocation-failure fallback keeps the existing input lock while sending.
    transferFallback(stage,completed,total,0);
}
void restoreProgress(RestoreResult result){
    restoreResult=result;
    if(!aptShouldClose() && reviewingRestore)draw("");
}
int main(void){
    gfxInit(LINK_LCD_FORMAT,LINK_LCD_FORMAT,false);
    consoleInit(GFX_TOP,&top);
    consoleInit(GFX_BOTTOM,&bottom);
    gfxSetDoubleBuffering(GFX_TOP,true);
    gfxSetDoubleBuffering(GFX_BOTTOM,true);
    browserInit();
    linkLifecycleInit();
    void *mem=memalign(4096,1<<20);
    bool am=R_SUCCEEDED(amInit()),ps=R_SUCCEEDED(psInit());
    bool net=mem && R_SUCCEEDED(socInit(mem,1<<20));
    count=am?scan():-1;
    const char *status=!ps?"Random service unavailable.":!net?"Network service unavailable.":"Ready to pair";
    draw(status);
    time_t displayedMinute=time(NULL)/60;
    while(aptMainLoop()){
        if(linkRestored()){
            confirm=false;restoreConfirm=false;copyDeleting=false;copyActions=false;
            if(browsingCopies && !reviewingRestore)refreshCopies();
            if(reviewingRestore)reviewRestore(restoreGame);
            if(!paired && !showingResult)status="Returned to Dexarium. Pair to connect.";
            draw(status);
        }
        gspWaitForVBlank();
        hidScanInput();
        u32 keys=hidKeysDown();
        if(reviewingRestore){
            if(keys&(KEY_B|KEY_START)){reviewingRestore=false;restoreConfirm=false;free(restorePlan);restorePlan=NULL;draw(status);continue;}
            if(!restoreVisible)continue;
            if(keys&KEY_X)restoreDetails=!restoreDetails;
            else if(keys&KEY_Y){restoreRecovery=!restoreRecovery;reviewRestore(restoreGame);}
            else if(restoreCount>0 && (keys&(KEY_UP|KEY_DOWN))){restoreIndex=(restoreIndex+((keys&KEY_UP)?restoreCount-1:1))%restoreCount;reviewRestore(restoreGame);}
            else if(keys&KEY_A){
                if(restoreResult.state!=RestoreReady){reviewRestore(restoreGame);draw(status);continue;}
                if(!restoreConfirm)restoreConfirm=true;
                else if(restorePlan && restoreCount>0){restoreResult=restoreRun(restorePlan,true,!silverLiveEnabled());restoreConfirm=false;hidScanInput();}
            }
            if(keys)draw(status);
            continue;
        }
        if(browsingCopies){
            if(keys&KEY_START)break;
            if(keys&(KEY_L|KEY_R)){browsingCopies=false;free(savedCopies);savedCopies=NULL;section=(enum Section)adjacentTab(Copies,(keys&KEY_R)?1:-1);draw(status);continue;}
            if(!copiesVisible){if(keys&KEY_B){browsingCopies=false;section=Library;free(savedCopies);savedCopies=NULL;draw(status);}continue;}
            if(copyDeleting){
                if(keys&KEY_B)copyDeleting=false;
                else if((keys&KEY_A) && copyCount>0){
                    copyNotice=copyDelete(RESTORE_ROOT,&savedCopies[copyIndex],true)?"Received copy removed. Recovery and shared files retained.":"Could not safely remove this copy. Files were retained for review.";
                    copyDeleting=false;refreshCopies();
                }
                if(keys)draw(status);
                continue;
            }
            if(keys&KEY_B){
                if(copyDeleting)copyDeleting=false;
                else if(copyAdvanced)copyAdvanced=false;
                else if(copyActions)copyActions=false;
                else{browsingCopies=false;free(savedCopies);savedCopies=NULL;section=Library;}
            }else if(keys&KEY_X)copyAdvanced=!copyAdvanced;
            else if(keys&(KEY_UP|KEY_DOWN)){
                if(copyActions && copyCount>0){do{copyAction=(copyAction+((keys&KEY_UP)?4:1))%5;}while(!copyActionAllowed(&savedCopies[copyIndex],copyAction));}
                else if(copyCount>0){copyIndex=(copyIndex+((keys&KEY_UP)?copyCount-1:1))%copyCount;copyNotice="";}
            }else if(copyCount>0 && (keys&KEY_Y) && copyAdvanced){
                SavedCopy *c=&savedCopies[copyIndex];
                restoreGame=(Game){.id=c->title,.name=c->game,.size=c->size,.filename=c->size==32768 || c->size==32784?"/sav.dat":"/main"};
                reviewingRestore=true;restoreRecovery=true;restoreDetails=false;restoreIndex=0;restoreCount=1;memcpy(restoreIds[0],c->id,33);reviewRestore(restoreGame);
            }else if(copyCount>0 && (keys&KEY_A)){
                SavedCopy *c=&savedCopies[copyIndex];
                if(!copyActions)copyActions=true;
                else if(!copyActionAllowed(c,copyAction))copyNotice="This action is unavailable. Your copies remain safe; view details for the reason.";
                else if(copyAction==0 || copyAction==3)copyAdvanced=true;
                else if(copyAction==1)copyNotice="Not tested for live restoration. Keep the copy safely.";
                else if(copyAction==2){
                    char name[33]={0};SwkbdState keyboard;swkbdInit(&keyboard,SWKBD_TYPE_NORMAL,2,32);
                    swkbdSetHintText(&keyboard,"Name this protected copy");
                    if(swkbdInputText(&keyboard,name,sizeof name)==SWKBD_BUTTON_CONFIRM){
                        hidScanInput();
                        copyNotice=copyKeep(RESTORE_ROOT,c,name,true)?"Named copy kept. Your game stays unchanged.":"Could not keep this name. Existing copies remain safe.";refreshCopies();
                    }
                }else copyNotice="Cleanup will be available after safety checks.";
            }
            if(keys)draw(status);
            continue;
        }
        if(showingResult && receivingReturn && transferVerified){
            if(!receivedVisible){if(keys&(KEY_A|KEY_B)){showingResult=false;draw(status);}continue;}
            if(keys&(KEY_UP|KEY_DOWN))receiveChoice=receiveChoice==1?2:1;
            else if(keys&KEY_B){showingResult=false;}
            else if(keys&KEY_A){
                if(receiveChoice==0)status="Live restoration is not verified. Keep this copy safely for later.";
                else{
                    refreshCopies();
                    bool found=false;for(int i=0;i<copyCount;i++)if(!strcmp(savedCopies[i].id,receivedCopyId())){copyIndex=i;found=true;}
                    if(receiveChoice==1 && found){
                        SavedCopy *c=&savedCopies[copyIndex];
                        status=copyKeep(RESTORE_ROOT,c,*c->name?c->name:c->game,true)?"Copy kept for later. Your game stays unchanged.":"Copy is on SD. Open Copies to review its status.";
                        free(savedCopies);savedCopies=NULL;
                    }else{browsingCopies=true;copyActions=copyAdvanced=copyDeleting=false;copyNotice="";section=Copies;}
                    showingResult=false;
                }
            }
            if(keys)draw(status);
            continue;
        }
        if(showingResult){
            if(keys&KEY_X){transferAdvanced=!transferAdvanced;draw(status);continue;}
            if(keys&(KEY_A|KEY_B|KEY_TOUCH)){
                showingResult=false;
                draw(status);
            }
            continue;
        }
        if(keys&KEY_START)break;
        if(!keys){
            time_t minute=time(NULL)/60;
            if(minute!=displayedMinute){displayedMinute=minute;draw(status);}
            continue;
        }
        if(keys&KEY_TOUCH){
            touchPosition t;hidTouchRead(&t);
            if(about){if(t.py>=151 && t.py<186)keys|=KEY_B;}
            else if(t.py<34){section=(enum Section)(t.px/80);confirm=false;if(section==Copies){browsingCopies=true;copyActions=copyAdvanced=copyDeleting=false;copyNotice="";refreshCopies();}draw(status);continue;}
            else if(section==Transfer && !confirm && t.py>=73 && t.py<126 && t.px>=12 && t.px<308){
                receivingReturn=t.px>=160;confirm=false;draw(status);continue;
            }
            else if(t.px>=12 && t.px<308){
                bool left=t.px<156,right=t.px>=164;
                if(t.py>=99 && t.py<134){
                    if(section!=Library)keys|=KEY_A;
                    else if(left || right)keys|=left?KEY_LEFT:KEY_RIGHT;
                }else if(t.py>=146 && t.py<181){
                    if(section==Library)keys|=KEY_A;
                    else if(section==Transfer)keys|=KEY_B;
                    else if(!paired && (left || right))keys|=left?KEY_X:KEY_Y;
                }
            }
        }
        if(about){if(keys&(KEY_SELECT|KEY_B)){about=false;draw(status);}continue;}
        if(keys&KEY_SELECT)about=true;
        else if(keys&KEY_L){section=(enum Section)adjacentTab(section,-1);confirm=false;if(section==Copies){browsingCopies=true;refreshCopies();}}
        else if(keys&KEY_R){section=(enum Section)adjacentTab(section,1);confirm=false;if(section==Copies){browsingCopies=true;refreshCopies();}}
        else if(section==Library && (keys&KEY_X)){count=am?scan():-1;indexGame=0;confirm=false;}
        else if(section==Library){
            if(count>0 && (keys&(KEY_LEFT|KEY_RIGHT)))indexGame=(indexGame+((keys&KEY_LEFT)?count-1:1))%count;
            else if(count>0 && (keys&KEY_A))section=paired?Transfer:Connection;
            else continue;
        }else if(section==Connection){
            if(paired && (keys&KEY_A))section=Transfer;
            else if(!paired && ps && net && (keys&(KEY_A|KEY_X|KEY_Y))){
                int mode=(keys&KEY_Y)?2:(keys&KEY_X)?1:0;
                draw(mode?"Connecting...":"Aim at the Desktop QR. B to cancel.");
                status=pairDesktop(mode);
                if(paired)section=Transfer;
            }else continue;
        }else if(keys&(KEY_LEFT|KEY_RIGHT)){
            receivingReturn=transferChoice(receivingReturn,(keys&KEY_RIGHT)?1:-1);confirm=false;
        }else if(keys&KEY_Y){
            browsingCopies=true;copyActions=copyAdvanced=copyDeleting=false;copyNotice="";copyIndex=copyAction=0;refreshCopies();
        }else if(keys&KEY_X){receivingReturn=!receivingReturn;confirm=false;status=receivingReturn?"SD staging only. Live saves are not written.":"Send an encrypted copy to Desktop.";}
        else if(keys&KEY_B){section=Library;confirm=false;}
        else if(keys&KEY_A){
            if(!paired)section=Connection;
            else if(count<=0)section=Library;
            else if(!confirm){confirm=true;status="Check the game, then confirm.";}
            else{
                confirm=false;
                status=receivingReturn?receiveReturn(games[indexGame],&transferVerified):sendGame(games[indexGame],&transferVerified);
                transferAdvanced=false;transferDetails=status;
                if(!transferVerified)status="Could not finish. Your game is unchanged. Keep any saved copies and check the connection or selected game. X opens details.";
                receiveChoice=1;showingResult=!aptShouldClose();
                hidScanInput(); // Discard button presses made during the modal wait.
            }
        }else continue;
        if(!aptShouldClose())draw(status);
    }
    free(savedCopies);
    free(restorePlan);
    linkLifecycleExit();
    cameraStop();
    forget();
    if(net)socExit();
    free(mem);
    if(ps)psExit();
    if(am)amExit();
    browserExit();
    gfxExit();
    return 0;
}
