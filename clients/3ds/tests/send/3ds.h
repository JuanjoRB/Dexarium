#pragma once
#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
typedef uint8_t u8;typedef uint16_t u16;typedef uint32_t u32;typedef uint64_t u64;
typedef struct {int unused;} SwkbdState;
enum {SWKBD_TYPE_NORMAL,SWKBD_TYPE_NUMPAD,SWKBD_PASSWORD_HIDE_DELAY,SWKBD_BUTTON_CONFIRM};
#define R_SUCCEEDED(r) ((r)>=0)
#define R_FAILED(r) ((r)<0)
void swkbdInit(SwkbdState*,int,int,int);
void swkbdSetPasswordMode(SwkbdState*,int);
void swkbdSetHintText(SwkbdState*,const char*);
int swkbdInputText(SwkbdState*,char*,size_t);
int PS_GenerateRandomBytes(void*,size_t);
bool aptMainLoop(void);
bool aptShouldClose(void);
u64 osGetTime(void);
