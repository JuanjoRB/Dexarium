from pathlib import Path
import re
import struct

source = Path("build/covers.rgb565").read_bytes()
blob = Path("build/gpu-covers.bin").read_bytes()
records = re.findall(r"{(\d+),(\d+)}",Path("build/gpu-covers.h").read_text())
assert len(records)==23
def offset(x,y):
    morton = sum(((x>>bit)&1)<<(bit*2) | ((y>>bit)&1)<<(bit*2+1) for bit in range(3))
    return ((y//8)*16+x//8)*64+morton
for image,(start,size) in enumerate(records):
    sheet=blob[int(start):int(start)+int(size)]
    assert len(sheet)==65557
    assert struct.unpack_from("<H",sheet,0)[0]==1
    assert sheet[2]==0x24 and sheet[3:5]==b"\0\0" # 128x128 RGBA8, no mipmaps.
    assert struct.unpack_from("<6H",sheet,5)==(116,116,0,1024,928,96)
    assert sheet[17:21]==bytes.fromhex("00000001") # Uncompressed 65536 bytes.
    pixels=sheet[21:]
    for y in range(116):
        for x in range(116):
            v=struct.unpack_from("<H",source,(image*116*116+y*116+x)*2)[0]
            expected=bytes((255,(v&31)*255//31,((v>>5)&63)*255//63,(v>>11)*255//31))
            index=offset(x,y)*4
            assert pixels[index:index+4]==expected,(image,x,y)
print("Passed all 23 sprite-sheet headers, bounds, UVs and source-pixel checks")
