"""Cross-check the runtime RGB565 tiling against the installed tex3ds tool."""
from pathlib import Path
import shutil
import struct
import subprocess
import zlib

tool = shutil.which("tex3ds")
if not tool:
    raise SystemExit("tex3ds is required for the reference conversion check")
source = Path("build/covers.rgb565").read_bytes()[:116*116*2]
rows = bytearray()
for y in range(128):
    rows.append(0)
    for x in range(128):
        pixel = struct.unpack_from("<H", source, (y*116+x)*2)[0] if x<116 and y<116 else 0
        rows.extend(((pixel>>11)<<3, ((pixel>>5)&63)<<2, (pixel&31)<<3))

def chunk(kind, data):
    return struct.pack(">I",len(data))+kind+data+struct.pack(">I",zlib.crc32(kind+data))

image = (b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",128,128,8,2,0,0,0))+
         chunk(b"IDAT",zlib.compress(rows))+chunk(b"IEND",b""))
Path("build/cover-test.png").write_bytes(image)
subprocess.run([tool,"-r","-f","rgb565","-z","none","-o","build/cover-tex3ds.rgb565","build/cover-test.png"],check=True)
reference = Path("build/cover-tex3ds.rgb565").read_bytes()
assert reference[:4] == bytes.fromhex("00008000"), "Unexpected tex3ds compression header"
assert reference[4:] == Path("build/cover-test.rgb565").read_bytes(), "GPU tiling differs from tex3ds"
print("Passed RGB565 color, row orientation and Morton layout comparison with tex3ds")
