#pragma once
#include <stdbool.h>
#include <stddef.h>
typedef enum {
    APTHOOK_ONSUSPEND,APTHOOK_ONRESTORE,APTHOOK_ONSLEEP,APTHOOK_ONWAKEUP,APTHOOK_ONEXIT
} APT_HookType;
typedef struct {int registered;} aptHookCookie;
void aptHook(aptHookCookie *cookie,void (*callback)(APT_HookType,void*),void *context);
void aptUnhook(aptHookCookie *cookie);
