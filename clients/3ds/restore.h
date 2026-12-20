#pragma once
#include "games.h"
#include "return_copy.h"
#define SILVER_SAVE_SIZE 32784
#define RESTORE_LIMIT 8
#define RESTORE_ROOT "sdmc:/3ds/DexariumLink"
typedef enum {RestoreReady,RestoreAttention,RestoreWriting,RestoreVerified,RestoreRecoveryNeeded,RestoreLocked} RestoreState;
typedef struct {RestoreState state;const char *message;const char *step;Result code;bool touched;} RestoreResult;
typedef struct {
    Game game;char root[132],transaction[33];bool recovery;
    u8 header[RETURN_HEADER],original[SILVER_SAVE_SIZE],working[SILVER_SAVE_SIZE],observed[32];
} RestorePlan;
// A candidate adapter is not hardware qualification. The production gate is closed.
bool silverLiveEnabled(void);
bool silverLayout(Game game);
RestoreResult silverRead(Game game,u8 out[SILVER_SAVE_SIZE]);
RestoreResult silverWrite(Game game,const u8 data[SILVER_SAVE_SIZE],const u8 expected[32]);
// Discovery is bounded; no "latest transaction" is silently selected for writing.
int restoreList(const char *root,char ids[RESTORE_LIMIT][33]);
RestoreResult restoreInspect(RestorePlan *plan,Game game,const char *root,const char *id,bool recovery);
RestoreResult restoreRun(RestorePlan *plan,bool confirmed,bool dryRun);
void restoreProgress(RestoreResult result);
