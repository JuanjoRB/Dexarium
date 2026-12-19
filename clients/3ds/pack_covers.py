"""Build local GPU sprite sheets from the retained RGB565 cover source."""
from pathlib import Path
import struct
import subprocess
import zlib

source = Path("build/covers.rgb565").read_bytes()
assert len(source) == 23*116*116*2
def chunk(kind, data):
    return struct.pack(">I",len(data))+kind+data+struct.pack(">I",zlib.crc32(kind+data))
blob = bytearray()
records = []
for image in range(23):
    values=struct.unpack_from("<13456H",source,image*116*116*2)
    assert len(set(values))>16,"Refusing to package blank cover artwork"
    rows = bytearray()
    for y in range(116):
        rows.append(0)
        for x in range(116):
            v = struct.unpack_from("<H",source,(image*116*116+y*116+x)*2)[0]
            rows.extend(((v>>11)*255//31,((v>>5)&63)*255//63,(v&31)*255//31,255))
    png = (b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",116,116,8,6,0,0,0))+
           chunk(b"IDAT",zlib.compress(rows))+chunk(b"IEND",b""))
    Path("build/packed-cover.png").write_bytes(png)
    subprocess.run(["tex3ds","-f","rgba8","-z","none","-o","build/packed-cover.t3x","build/packed-cover.png"],check=True)
    while len(blob)%4:blob.append(0)
    data = Path("build/packed-cover.t3x").read_bytes()
    records.append((len(blob),len(data)))
    blob.extend(data)
Path("build/gpu-covers.bin").write_bytes(blob)
Path("build/gpu-covers.h").write_text(
    "static const struct {unsigned offset,size;} packedCovers[]={\n"+
    "".join("{%d,%d},\n"%r for r in records)+"};\n")
print("Prepared 23 RGBA8 sprite sheets from existing cover pixels")
