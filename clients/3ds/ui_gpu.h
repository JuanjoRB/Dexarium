#pragma once
#include "games.h"
bool browserInit(void);
void browserExit(void);
bool browserDraw(int count,int selection,bool connected,int tab,bool confirm,bool about,
    const char *address,const char *status,bool receiving);
bool browserCamera(int count,const u16 *pixels,const char *stage,unsigned pulse);

bool browserTransfer(int count,const char *stage,size_t completed,size_t total,int result,bool receiving);

bool browserReceived(Game game,int choice,const char *notice);
