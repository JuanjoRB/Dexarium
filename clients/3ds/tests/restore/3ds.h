#pragma once
#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include <string.h>
typedef uint8_t u8;typedef uint16_t u16;typedef uint32_t u32;typedef uint64_t u64;
typedef int32_t Result;typedef unsigned Handle;typedef unsigned FS_Archive;
typedef struct {unsigned type,size;const void *data;} FS_Path;
enum {MEDIATYPE_SD=1,MEDIATYPE_GAME_CARD=2,ARCHIVE_USER_SAVEDATA=0x567890B2,PATH_BINARY=2,PATH_ASCII=3,
      FS_OPEN_READ=1,FS_OPEN_WRITE=2,ARCHIVE_ACTION_COMMIT_SAVE_DATA=0};
#define R_FAILED(r) ((r)<0)
static inline FS_Path fsMakePath(unsigned type,const char *p){return (FS_Path){type,(unsigned)strlen(p)+1,p};}
Result FSUSER_OpenArchive(FS_Archive*,unsigned,FS_Path);
Result FSUSER_OpenFile(Handle*,FS_Archive,FS_Path,unsigned,unsigned);
Result FSFILE_GetSize(Handle,u64*);
Result FSFILE_Read(Handle,u32*,u64,void*,u32);
Result FSFILE_Write(Handle,u32*,u64,const void*,u32,u32);
Result FSFILE_Flush(Handle);
Result FSFILE_Close(Handle);
Result FSUSER_CloseArchive(FS_Archive);
Result FSUSER_ControlArchive(FS_Archive,unsigned,void*,u32,void*,u32);
bool aptMainLoop(void);
bool aptShouldClose(void);
