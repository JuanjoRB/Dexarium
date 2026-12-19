#!/usr/bin/env python3
"""Install or update the pinned PokeAPI static front pack outside Dexarium."""
import csv
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import zlib

REV = "d7b009d97244ac1454f6ef44ed808ad5b9f8edab"
TREE = "291eade958cd62a0a74630ab2fc7923efb85fd2a"
DATA = "8ad646541e6b13fd4a51734ea7444bfd4da224be"
CSV = {
    "pokemon": "eb8a7f59134bf3763a0f3072a7794cb097413e6f6027c380a92dd8d63082ab80",
    "pokemon_species": "e66e2eeb25fd3836b0ebab6bf87bbf01960aa3c0555e2bac495fa8393c5e0c45",
    "pokemon_forms": "99bf8f7ad4dc1f2e291357a090cef6a575623ec3cbf9030d0e33656e6e608ae2",
}
ROOT = "sprites/pokemon/versions/generation-v/black-white"
FRONTS = ("", "shiny", "female", "shiny/female")
RAW = "https://raw.githubusercontent.com/PokeAPI"
DEST = Path.home() / ".dexarium" / "sprites"


def sha(data):
    return hashlib.sha256(data).hexdigest()


def require(ok, message):
    if not ok:
        raise ValueError(message)


def fetch(work):
    repo = work / "upstream"
    subprocess.run(["git", "clone", "-q", "--filter=blob:none", "--no-checkout", "--depth=1",
                    "--revision", REV, "https://github.com/PokeAPI/sprites.git", str(repo)], check=True)
    def git(*args):
        subprocess.run(["git", "-C", str(repo), *args], check=True)
    git("sparse-checkout", "set", "--no-cone", f"/{ROOT}/*.png", f"!/{ROOT}/*/",
        f"/{ROOT}/female/", f"/{ROOT}/shiny/", "/LICENCE.txt")
    git("checkout", "-q", "--detach", REV)
    for name in CSV:
        subprocess.run(["curl", "-fsSL", "--retry", "3", "--max-time", "90",
                        f"{RAW}/pokeapi/{DATA}/data/v2/csv/{name}.csv",
                        "-o", str(work / (name + ".csv"))], check=True)


def png(data, path):
    require(data[:8] == b"\x89PNG\r\n\x1a\n" and data[16:24] == b"\0\0\0\x60"*2,
            f"Unexpected PNG header {path}")
    offset = 8
    while offset + 12 <= len(data):
        size = int.from_bytes(data[offset:offset+4], "big")
        chunk = data[offset+4:offset+8+size]
        offset += 12 + size
        require(offset <= len(data) and zlib.crc32(chunk) == int.from_bytes(data[offset-4:offset], "big"),
                f"Invalid PNG chunk {path}")
        if chunk == b"IEND":
            require(offset == len(data) or (path == "shiny/10035.png" and data[offset:] == b"\0\0"),
                    f"Unexpected trailing bytes {path}")
            return data[:offset]
    raise ValueError(f"Missing PNG end {path}")


def build(work):
    repo = work / "upstream"
    def git(*args):
        return subprocess.check_output(["git", "-C", str(repo), *args], text=True).strip()
    require(git("rev-parse", "HEAD") == REV and git("rev-parse", "HEAD:" + ROOT) == TREE,
            "Sprite revision mismatch")
    def rows(name):
        path = work / (name + ".csv")
        require(sha(path.read_bytes()) == CSV[name], "Mapping checksum mismatch: " + name)
        with path.open(encoding="utf-8") as source:
            return list(csv.DictReader(source))
    species = {int(r["id"]): r["identifier"] for r in rows("pokemon_species")}
    pokemon = {int(r["id"]): r for r in rows("pokemon")}
    forms = rows("pokemon_forms")
    assets, images, originals = {}, {}, {}
    for line in git("ls-tree", "-r", "HEAD:" + ROOT).splitlines():
        meta, path = line.split("\t")
        folder, _, name = path.rpartition("/")
        if folder not in FRONTS or not name.endswith(".png"):
            continue
        index, _, suffix = name[:-4].partition("-")
        if index in ("0", "egg", "substitute"):
            continue
        row = pokemon[int(index)]
        number = int(row["species_id"])
        base = species[number]
        require(row["identifier"].startswith(base), "Unexpected species naming")
        form = suffix or row["identifier"][len(base):].lstrip("-") or None
        if int(index) == number:
            form = suffix or None
        shiny = folder.startswith("shiny")
        gender = "Female" if folder.endswith("female") else None
        source = (repo / ROOT / path).read_bytes()
        blob = hashlib.sha1(f"blob {len(source)}\0".encode() + source).hexdigest()
        require(meta == "100644 blob " + blob, f"Sprite hash mismatch {path}")
        data = png(source, path)
        key = number, form, shiny, gender
        require(key not in assets, f"Duplicate {key}")
        digest = sha(data)
        filename = digest + ".png"
        images[filename] = data
        originals[path] = sha(source)
        assets[key] = dict(Species=number, Form=form, Gender=gender, Shiny=shiny, Orientation="Front",
                           Path=filename, Source=f"{RAW}/sprites/{REV}/{ROOT}/{path}",
                           Creator="PokeAPI collection · official and community artwork (Smogon contributors)",
                           License="Images © The Pokémon Company per LICENCE.txt. Community rights reserved. Local only.",
                           Version=REV, Sha256=digest.upper())

    def alias(key, source):
        if source in assets and key not in assets:
            assets[key] = dict(assets[source], Form=key[1], Gender=key[3])

    # PokeAPI uses both numeric alternate Pokémon and named cosmetic variants.
    for (n, form, shiny, gender) in list(assets):
        if form == "female":
            alias((n, None, shiny, "Female"), (n, form, shiny, gender))
        if form == "female-mega":
            alias((n, "mega", shiny, "Female"), (n, form, shiny, gender))
    for row in forms:
        n = int(row["pokemon_id"])
        if n in species and row["is_default"] == "1" and row["form_identifier"]:
            for shiny in (False, True):
                alias((n, row["form_identifier"], shiny, None), (n, None, shiny, None))

    report = dict(revision=REV, mapping=DATA, mapping_sha256=CSV, upstream_files=len(originals),
                  unique_pngs=len(images), catalog_keys=len(assets), upstream_sha256=originals,
                  missing={}, coverage={})
    for shiny, label in [(False, "regular"), (True, "shiny")]:
        absent = [n for n in species if (n, None, shiny, None) not in assets]
        require(not absent, f"Missing National Dex species {absent}")
        report["coverage"][label] = len(species)
        available = {species[n] + ("-" + form if form else "")
                     for n, form, color, gender in assets if color == shiny and not gender}
        report["missing"][label] = sorted({r["identifier"] for r in forms} - available)
        report["coverage"][label+"_forms"] = len(forms) - len(report["missing"][label])
        report["coverage"][label+"_female"] = sum(
            gender == "Female" and color == shiny for _, _, color, gender in assets)
        report["missing"][label+"_female"] = sorted(
            str(n) + ("-" + form if form else "") for n, form, color, gender in assets
            if gender and color != shiny and (n, form, shiny, gender) not in assets)
        report["missing"][label+"_unpaired"] = sorted(
            str(n) + ("-" + form if form else "") for n, form, color, gender in assets
            if not gender and color != shiny and (n, form, shiny, None) not in assets)
    manifest = []
    for (n, form, shiny, gender), asset in assets.items():
        manifest.append(dict(asset, Id=f"bw-{n}-{form or 'base'}-{'s' if shiny else 'r'}-{gender or 'all'}"))
    require(len({a["Id"] for a in manifest}) == len(manifest), "Duplicate asset ID")
    manifest = json.dumps(manifest, separators=(",", ":"), ensure_ascii=False).encode()
    require(len(manifest) <= 4000000, "Catalog index too large")
    report["manifest_sha256"] = sha(manifest)
    return manifest, images, report


def install(work):
    manifest, images, report = build(work)
    DEST.mkdir(parents=True, exist_ok=True)
    require(not DEST.is_symlink() and Path(__file__).resolve().parents[1] not in DEST.resolve().parents,
            "Choose a local directory outside the source tree")
    index = DEST / "manifest.json"
    require(not index.is_symlink(), "Refusing a linked manifest")
    if index.exists():
        previous = sha(index.read_bytes())
        receipt = DEST / ("coverage-" + previous + ".json")
        require(receipt.is_file() and json.loads(receipt.read_bytes())["manifest_sha256"] == previous,
                "Existing custom or modified pack. Move it aside before installation.")
    # Immutable content names let the current manifest remain usable during updates.
    def publish(name, data, replace=False):
        target = DEST / name
        require(not target.is_symlink(), "Unexpected symlink: " + name)
        if not replace and target.exists():
            require(target.read_bytes() == data, "Conflicting file: " + name)
            return
        with tempfile.NamedTemporaryFile(dir=DEST, delete=False) as stream:
            stream.write(data)
        temp = Path(stream.name)
        try:
            require(temp.read_bytes() == data, "Staging verification failed")
            if replace:
                os.replace(temp, target)
            else:
                os.link(temp, target)
        finally:
            temp.unlink(missing_ok=True)
    for name, data in images.items():
        publish(name, data)
    publish("LICENCE-" + REV + ".txt", (work / "upstream/LICENCE.txt").read_bytes())
    coverage = "coverage-" + sha(manifest) + ".json"
    publish(coverage, json.dumps(report, indent=2, sort_keys=True).encode())
    publish("manifest.json", manifest, replace=True)
    print(DEST / coverage)
    print(report["coverage"], len(images), "unique PNGs,", report["catalog_keys"], "keys")
    print("Missing keys:", {k: len(v) for k, v in report["missing"].items()})


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="dexarium-sprites-") as directory:
        work = Path(directory)
        fetch(work)
        install(work)
