"""Generate the Dexarium archive mark and silent HOME banner."""
import struct, wave, zlib
def chunk(name, data):
    return struct.pack(">I",len(data))+name+data+struct.pack(">I",zlib.crc32(name+data))
def render(name,w,h,scale):
    mark=["  ######  "," ######## ","##rrrrrr##","#rrwwwwrr#","#rrw##wrr#","##########","#gggggggg#","#gg####gg#","#gggggggg#"," ######## "]
    colors={" ":"f6f2e9","#":"202927","r":"e55235","w":"ffffff","g":"75afa3"}
    data=bytearray()
    for y in range(h):
        data.append(0)
        for x in range(w):
            a,b=(x-w//2)//scale+5,(y-h//2)//scale+5
            c=mark[b][a] if 0<=a<10 and 0<=b<10 else " "
            data.extend(bytes.fromhex(colors[c]))
    with open("build/"+name+".png","wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",w,h,8,2,0,0,0))+
                chunk(b"IDAT",zlib.compress(data))+chunk(b"IEND",b""))
render("icon",48,48,4)
render("banner",256,128,10)
with wave.open("build/silent.wav","wb") as f:
    f.setparams((1,2,22050,0,"NONE","NONE"))
    f.writeframes(bytes(4410))
