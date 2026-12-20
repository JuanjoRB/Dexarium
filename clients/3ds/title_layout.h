#pragma once
#include <stdint.h>
#include <stdbool.h>
// Filename is an archive property, not a consequence of payload size.
static const struct {uint32_t low,size;const char *name,*filename;bool installedOnly;} titles[]={
    {0x55D00,0x65600,"X","/main",false},{0x55E00,0x65600,"Y","/main",false},
    {0x11C400,0x76000,"Omega Ruby","/main",false},{0x11C500,0x76000,"Alpha Sapphire","/main",false},
    {0x164800,0x6BE00,"Sun","/main",false},{0x175E00,0x6BE00,"Moon","/main",false},
    {0x1B5000,0x6CC00,"Ultra Sun","/main",false},{0x1B5100,0x6CC00,"Ultra Moon","/main",false},
    {0x171000,32768,"Red VC","/sav.dat",true},{0x171100,32768,"Blue VC","/sav.dat",true},{0x171200,32768,"Yellow VC","/sav.dat",true},
    {0x172600,32784,"Gold VC","/sav.dat",true},{0x172700,32784,"Silver VC","/sav.dat",true},{0x172800,32784,"Crystal VC","/sav.dat",true}
};
