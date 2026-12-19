from pathlib import Path
import struct
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[2]))
from convert_covers import bitmap_pixels

def fixture(top_down,bits):
    stride=8*bits//8
    rows=bytearray()
    order=range(8) if top_down else range(7,-1,-1)
    for y in order:
        for x in range(8):
            rows.extend((y*16,x*24,(x+y)*16))
            if bits==32:rows.append(255)
    masks=struct.pack("<4I",0xff0000,0xff00,0xff,0xff000000) if bits==32 else b""
    offset=54+len(masks)
    return (struct.pack("<2sIHHI",b"BM",offset+len(rows),0,0,offset)+
            struct.pack("<IiiHHIIiiII",40,8,-8 if top_down else 8,1,bits,3 if bits==32 else 0,len(rows),0,0,0,0)+
            masks+rows)
reference=bitmap_pixels(fixture(False,24))
for top_down in (False,True):
    for bits in (24,32):
        assert bitmap_pixels(fixture(top_down,bits))==reference
assert any(reference)
print("Passed top-down/bottom-up BMP and 24-bit/32-bit mask conversion checks")
