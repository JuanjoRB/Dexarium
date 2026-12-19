"""Original Dexarium cartridge placeholders, GPL-3.0-or-later.

No game artwork, downloaded images or image-library dependencies are used.
The order is shared with the authorized local-cover converter.
"""
from pathlib import Path
import struct
import sys
from convert_covers import NAMES

DIGITS = ("111101101101111", "010110010010111", "111001111100111",
          "111001111001111", "101101111001001", "111100111001111",
          "111100111101111", "111001010010010", "111101111101111",
          "111101111001111")


def covers():
    blob = bytearray()
    for index, _ in enumerate(NAMES):
        tile = bytearray(116*116*2)
        for y in range(116):
            for x in range(116):
                # A paper background and an original archive-cartridge motif.
                shade = y//3
                color = (246-shade, 242-shade, 233-shade)
                if 22<=x<94 and 15<=y<101:
                    color = (32, 41, 39)
                    if 28<=x<88 and 22<=y<65:
                        color = (117+index%4*9, 175-index%5*8, 163-index%3*12)
                    if 32<=x<84 and 72<=y<93:
                        color = (246, 242, 233)
                    if 39<=x<77 and 80<=y<85:
                        color = (32, 41, 39)
                # The stable one-based cover index, drawn with original 3x5 digits.
                for column, digit in enumerate(f"{index+1:02d}"):
                    dx, dy = (x-44-column*16)//4, (y-32)//4
                    if 0<=dx<3 and 0<=dy<5 and DIGITS[int(digit)][dy*3+dx]=="1":
                        color = (32, 41, 39)
                r, g, b = color
                struct.pack_into("<H", tile, (y*116+x)*2, ((r>>3)<<11)|((g>>2)<<5)|(b>>3))
        blob.extend(tile)
    return bytes(blob)


if __name__ == "__main__":
    destination = Path(sys.argv[1] if len(sys.argv)>1 else "build/placeholder-covers.rgb565")
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_bytes(covers())
    print(f"Generated {len(NAMES)} original Dexarium placeholder covers")
