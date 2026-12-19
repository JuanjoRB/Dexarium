"""Exercise the public cover build graph with original, synthetic artwork only."""
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
with tempfile.TemporaryDirectory() as folder:
    work = Path(folder)
    for name in ("Makefile", "placeholder_covers.py", "convert_covers.py", "pack_covers.py"):
        shutil.copyfile(ROOT/name, work/name)

    def make(*options):
        subprocess.run(["make", "-s", "-j2", *options, "build/gpu-covers.h", "build/gpu-covers.bin"],
                       cwd=work, check=True, stdout=subprocess.DEVNULL)

    make()
    source = work/"build/covers.rgb565"
    placeholder = source.read_bytes()
    assert len(placeholder)==23*116*116*2
    tiles = [placeholder[i*26912:(i+1)*26912] for i in range(23)]
    assert len(set(tiles))==23
    assert all(len(set(struct.unpack("<13456H",tile)))>16 for tile in tiles)
    header, blob = work/"build/gpu-covers.h", work/"build/gpu-covers.bin"
    assert header.read_text().count("},")==23
    assert len(blob.read_bytes())<2*1024*1024
    original_gpu = blob.read_bytes()
    times = [p.stat().st_mtime_ns for p in (source,header,blob)]
    make()
    assert times==[p.stat().st_mtime_ns for p in (source,header,blob)], "Unchanged build regenerated assets"
    blob.unlink()
    make()
    assert blob.read_bytes()==original_gpu
    header.unlink()
    make()
    assert blob.read_bytes()==original_gpu
    source.unlink()
    make()
    assert source.read_bytes()==placeholder

    # Simulate an authorized converter output. No proprietary test assets.
    local = work/"covers.rgb565"
    changed = bytearray(placeholder)
    changed[0:2] = b"\xff\xff"
    local.write_bytes(changed)
    make("COVER_SOURCE=covers.rgb565")
    assert source.read_bytes()==changed
    assert blob.read_bytes()!=original_gpu
    changed[2:4] = b"\xff\xff"
    local.write_bytes(changed)
    make("COVER_SOURCE=covers.rgb565")
    assert source.read_bytes()==changed
    make()
    assert source.read_bytes()==placeholder, "Public build retained local artwork"
    assert blob.read_bytes()==original_gpu
    assert local.read_bytes()==changed, "Local source artwork was modified"

print("Passed 23-cover indexing, deterministic pixels, GPU budget, deleted-output recovery, incremental and source-switch checks")
