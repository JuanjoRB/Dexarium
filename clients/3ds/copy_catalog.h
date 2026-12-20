#pragma once
#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "return_copy.h"
#define COPY_LIMIT 64
#define COPY_INFO 192
#define RECEIVE_HEADER 224
#define RECEIVE_OVERHEAD (RECEIVE_HEADER+28)
typedef struct {
    char id[33],game[32],trainer[65],name[33];uint64_t title,received;
    uint32_t size;uint8_t header[RETURN_HEADER];
    bool valid,working,recovery,kept,removed,restored,uncertain,originKnown,hasInfo,fromDesktop,recovered;
} SavedCopy;
bool copyActionAllowed(const SavedCopy *copy,int action);
const char *copyStatus(const SavedCopy *copy);
bool copyDate(uint64_t utc,char *out,size_t size);
int copyList(const char *root,SavedCopy entries[COPY_LIMIT]);
bool copyRead(const char *root,const char *id,const uint8_t header[RETURN_HEADER],bool recovery,uint8_t *out,size_t size);
bool copyKeep(const char *root,const SavedCopy *copy,const char *name,bool confirmed);
bool copyDelete(const char *root,const SavedCopy *copy,bool confirmed);
bool copyStage(const char *root,const uint8_t *extended,const uint8_t *original,const uint8_t *working,size_t size,char error[192],bool *duplicate);
bool copyText(const uint8_t *text,size_t length,size_t max);
