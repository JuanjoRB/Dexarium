#include <3ds.h>
#include "lifecycle.h"

static aptHookCookie cookie;
static unsigned interruption;
static bool restored;
static void onLifecycle(APT_HookType event,void *unused){
    (void)unused;
    switch(event){
        case APTHOOK_ONSUSPEND:
        case APTHOOK_ONSLEEP:
        case APTHOOK_ONEXIT:
            interruption++;
            networkSuspend();
            cameraStop();
            break;
        case APTHOOK_ONRESTORE:
        case APTHOOK_ONWAKEUP:
            restored=true;
            break;
        default:break;
    }
}
void linkLifecycleInit(void){aptHook(&cookie,onLifecycle,NULL);}
void linkLifecycleExit(void){aptUnhook(&cookie);}
unsigned linkInterruption(void){return interruption;}
bool linkRestored(void){bool value=restored;restored=false;return value;}
