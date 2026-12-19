#pragma once
#include <stdint.h>
#include <stddef.h>
typedef int (*LinkPost)(const char*,const uint8_t*,size_t,uint8_t*,size_t);
int manualKey(const char pin[7],const uint8_t random[32],LinkPost post,uint8_t key[16]);
