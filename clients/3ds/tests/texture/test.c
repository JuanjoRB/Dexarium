#include <assert.h>
#include <stdio.h>
#include <stdlib.h>
#include "../../texture_layout.h"

int main(int argc,char **argv){
    assert(argc==3);
    FILE *input=fopen(argv[1],"rb"),*output=fopen(argv[2],"wb");
    assert(input && output);
    uint16_t source[CoverPixels],tiled[TextureSide*TextureSide];
    for(unsigned image=0;image<CoverCount;image++){
        assert(fread(source,sizeof *source,CoverPixels,input)==CoverPixels);
        unsigned distinct=0;
        for(unsigned i=1;i<CoverPixels;i++)if(source[i]!=source[i-1])distinct++;
        assert(distinct>16); // Exercise layout conversion with nonuniform pixels.
        tileCover(tiled,source);
        for(unsigned y=0;y<128;y++)for(unsigned x=0;x<128;x++){
            uint16_t value=tiled[textureOffset(x,y,128)];
            assert(value==(x<116 && y<116?source[y*116+x]:0));
        }
        if(image==0)assert(fwrite(tiled,sizeof *tiled,128*128,output)==128*128);
    }
    assert(fgetc(input)==EOF);
    fclose(input);fclose(output);
    puts("Passed 23-cover tiled round-trip, bounds and padding checks");
}
