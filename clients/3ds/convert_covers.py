"""Regenerate the local cover blob from existing, authorized PNG sources."""
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

NAMES = ["X","Y","Omega Ruby","Alpha Sapphire","Sun","Moon","Ultra Sun","Ultra Moon",
         "Red","Blue","Yellow","Gold","Silver","Crystal","Diamond","Pearl","Platinum",
         "HeartGold","SoulSilver","Black","White","Black2","White2"]

def bitmap_pixels(data):
    start = struct.unpack_from("<I",data,10)[0]
    width,signed_height = struct.unpack_from("<ii",data,18)
    bits = struct.unpack_from("<H",data,28)[0]
    compression = struct.unpack_from("<I",data,30)[0]
    assert 0<width<=116 and 0<abs(signed_height)<=116 and bits in (24,32) and compression in (0,3)
    if compression==3:
        assert bits==32 and struct.unpack_from("<3I",data,54)==(0xFF0000,0xFF00,0xFF)
    height = abs(signed_height)
    stride = (width*bits+31)//32*4
    assert start+height*stride<=len(data)
    tile = bytearray(116*116*2)
    for y in range(height):
        source_y = y if signed_height<0 else height-1-y
        for x in range(width):
            index = start+source_y*stride+x*(bits//8)
            blue,green,red = data[index:index+3]
            value = ((red>>3)<<11)|((green>>2)<<5)|(blue>>3)
            target = ((y+(116-height)//2)*116+x+(116-width)//2)*2
            struct.pack_into("<H",tile,target,value)
    assert len(set(struct.unpack("<13456H",tile)))>16,"Blank or invalid cover"
    return tile

if __name__=="__main__":
    root3ds,rootOther = map(Path,sys.argv[1:3])
    blob = bytearray()
    with tempfile.TemporaryDirectory() as work:
        for i,name in enumerate(NAMES):
            source = (root3ds if i<8 else rootOther)/(name+".png")
            bitmap = Path(work)/"cover.bmp"
            subprocess.run(["sips","-s","format","bmp","-Z","116",str(source),"--out",str(bitmap)],
                           check=True,stdout=subprocess.DEVNULL)
            blob.extend(bitmap_pixels(bitmap.read_bytes()))
    Path("covers.rgb565").write_bytes(blob)
    print("Regenerated all 23 nonblank local covers")
