#pragma once
#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
#define RETURN_HEADER 106
#define RETURN_OVERHEAD (RETURN_HEADER+28)
// Format codes match Domain/LinkReturn.cs; no active-save writer is qualified.
uint8_t returnFormat(uint64_t title,uint8_t media,uint32_t size);
bool returnValidate(const uint8_t *header,size_t length,uint64_t title,uint8_t media,uint32_t size,
                    const uint8_t baseline[32],const uint8_t *working);
bool stageReturn(const char *root,const uint8_t header[RETURN_HEADER],const uint8_t *original,
                 const uint8_t *working,size_t size,char error[192]);

// Bound new staging without deleting originals, partial files or records.
bool returnCapacity(const char *root);
bool returnVerifyFile(const char *path,size_t size,const uint8_t hash[32]);
bool returnWriteFile(const char *path,const uint8_t *data,size_t size,const uint8_t hash[32]);
