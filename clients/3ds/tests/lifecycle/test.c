#include <assert.h>
#include <stdio.h>
#include "../../lifecycle.c"
static void (*hook)(APT_HookType,void*);
static int stops,disconnects;
static bool paired=true,scannerBusy=true;
void aptHook(aptHookCookie *cookie,void (*callback)(APT_HookType,void*),void *context){
    (void)context;cookie->registered=1;hook=callback;
}
void aptUnhook(aptHookCookie *cookie){assert(cookie->registered);cookie->registered=0;hook=NULL;}
bool cameraStop(void){stops++;scannerBusy=false;return true;}
void networkSuspend(void){disconnects++;paired=false;}
int main(void){
    linkLifecycleInit();assert(hook && !linkRestored());
    hook(APTHOOK_ONSUSPEND,NULL);
    assert(linkInterruption()==1 && !paired && !scannerBusy);
    hook(APTHOOK_ONRESTORE,NULL);
    assert(linkRestored() && !linkRestored());
    hook(APTHOOK_ONSLEEP,NULL);hook(APTHOOK_ONWAKEUP,NULL);
    assert(linkInterruption()==2 && linkRestored());
    hook(APTHOOK_ONSUSPEND,NULL);hook(APTHOOK_ONEXIT,NULL);
    assert(linkInterruption()==4 && stops==4 && disconnects==4);
    linkLifecycleExit();assert(!hook);
    puts("Passed HOME/restore, sleep/wake, suspended exit and hook cleanup checks");
}
