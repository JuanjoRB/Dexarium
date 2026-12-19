#pragma once
#include <stdint.h>
#include <stddef.h>

enum {CoverSide=116,TextureSide=128,CoverPixels=CoverSide*CoverSide,CoverCount=23};
static inline size_t textureOffset(unsigned x,unsigned y,unsigned width){
    unsigned tile=((y/8)*(width/8)+x/8)*64;
    unsigned morton=(x&1)|((y&1)<<1)|((x&2)<<1)|((y&2)<<2)|((x&4)<<2)|((y&4)<<3);
    return tile+morton;
}
static inline void tileCover(uint16_t *dest,const uint16_t *source){
    for(unsigned i=0;i<TextureSide*TextureSide;i++)dest[i]=0;
    for(unsigned y=0;y<CoverSide;y++)
        for(unsigned x=0;x<CoverSide;x++)
            dest[textureOffset(x,y,TextureSide)]=source[y*CoverSide+x];
}
