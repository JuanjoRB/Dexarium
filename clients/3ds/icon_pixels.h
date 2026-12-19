#pragma once
#include <stdint.h>
#include "texture_layout.h"

// HOME Menu SMDH stores an 8x8-tiled 48px RGB565 icon. DS banners
// store a tiled 32px indexed icon with a BGR555 palette at 0x220.
static inline void decodeGameIcon(const uint8_t *metadata,int ds,uint16_t pixels[64*64]){
    unsigned side=ds?32:48;
    for(unsigned y=0;y<64;y++)for(unsigned x=0;x<64;x++){
        unsigned sx=x*side/64,sy=y*side/64;
        uint16_t color;
        if(ds){
            unsigned index=((sy/8)*4+sx/8)*64+(sy%8)*8+sx%8;
            unsigned palette=(metadata[0x20+index/2]>>(4*(index%2)))&15;
            unsigned offset=0x220+palette*2;
            uint16_t bgr=metadata[offset]|(metadata[offset+1]<<8);
            color=((bgr&31)<<11)|((bgr&992)<<1)|((bgr>>10)&31);
        }else{
            unsigned index=textureOffset(sx,sy,48);
            color=metadata[index*2]|(metadata[index*2+1]<<8);
        }
        pixels[y*64+x]=color;
    }
}
