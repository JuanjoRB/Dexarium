#pragma once
#include <3ds.h>
typedef struct {u64 id; const char *name; u32 size; u8 media; bool infrared; const char *filename;} Game;
extern Game games[20];
int scan(void);
bool readGame(Game game,u8 *out);
bool readArchiveSave(Game game,u8 *out);
const char *gameReadError(void);
void gameReadFailure(const char *message);
void icon(Game game);

const u16 *gameCover(Game game);

bool gameIcon(Game game,u16 pixels[64*64]);
