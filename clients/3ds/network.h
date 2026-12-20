#pragma once
#include "games.h"
extern char address[24];
extern bool paired;
const char *pairDesktop(int mode);
const char *sendGame(Game game,bool *verified);
void sendProgress(const char *stage,size_t completed,size_t total);
void forget(void);

const char *receiveReturn(Game game,bool *verified);

const char *receivedCopyId(void);
