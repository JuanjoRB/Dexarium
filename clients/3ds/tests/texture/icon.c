#include <assert.h>
#include <stdio.h>
#include <string.h>
#include "../../icon_pixels.h"
int main(void){
    uint8_t metadata[0x23c0]={0};
    uint16_t output[64*64];
    for(unsigned y=0;y<48;y++)for(unsigned x=0;x<48;x++){
        unsigned index=textureOffset(x,y,48)*2;
        uint16_t color=y*48+x;
        metadata[index]=color;metadata[index+1]=color>>8;
    }
    decodeGameIcon(metadata,0,output);
    for(unsigned y=0;y<64;y++)for(unsigned x=0;x<64;x++)
        assert(output[y*64+x]==(y*48/64)*48+x*48/64);
    memset(metadata,0,sizeof metadata);
    memset(metadata+0x20,0x21,512); // Alternating palette index 1 and 2.
    metadata[0x222]=31;metadata[0x225]=0x7c; // Red and blue BGR555.
    decodeGameIcon(metadata,1,output);
    for(unsigned y=0;y<64;y++)for(unsigned x=0;x<64;x++)
        assert(output[y*64+x]==((x/2)%2?0x001f:0xf800));
    puts("Passed SMDH tiling, DS palette conversion and icon scaling checks");
}
