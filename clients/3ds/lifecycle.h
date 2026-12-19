#pragma once
#include <stdbool.h>
void linkLifecycleInit(void);
void linkLifecycleExit(void);
unsigned linkInterruption(void);
bool linkRestored(void);
bool cameraStop(void);
void networkSuspend(void);
