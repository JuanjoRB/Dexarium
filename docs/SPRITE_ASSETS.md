# Canonical sprites

## Task 006.2 · PokeAPI front pack

From the project root, run `python3 scripts/install-sprites.py` to install or update to the revision pinned by this checkout. Requires Python 3.9+, Git with `clone --revision`, curl and GitHub access. Restart Dexarium. Settings should show **3402 local sprites**. This number counts lookup keys, including aliases. The installer refuses to replace an unrecognized manifest.

The installer downloads the static front directories of [Black/White](https://github.com/PokeAPI/sprites/tree/d7b009d97244ac1454f6ef44ed808ad5b9f8edab/sprites/pokemon/versions/generation-v/black-white) at `d7b009d97244ac1454f6ef44ed808ad5b9f8edab`. The [upstream credits](https://github.com/PokeAPI/sprites/blob/d7b009d97244ac1454f6ef44ed808ad5b9f8edab/README.md) identify Smogon community work for later species. The [repository notice](https://github.com/PokeAPI/sprites/blob/d7b009d97244ac1454f6ef44ed808ad5b9f8edab/LICENCE.txt) identifies separate image copyright. Keep these assets local and out of release bundles.

The user directory `~/.dexarium/sprites/` holds content-addressed PNGs, manifest.json, the upstream notice and a coverage report named by manifest SHA-256. The report lists every source hash and missing form. The manifest records the installed hash. Shiny Mega Charizard Y has two zero bytes after IEND upstream. Only those trailing bytes are omitted from its local PNG. The installer verifies Git blobs, CSV digests and PNG chunk checksums, then publishes the manifest last. Older content files remain available through updates.

### Coverage

| Static front lookup | Regular | Shiny |
| --- | ---: | ---: |
| National species | 1,025 / 1,025 | 1,025 / 1,025 |
| [PokeAPI form records](https://github.com/PokeAPI/pokeapi/blob/8ad646541e6b13fd4a51734ea7444bfd4da224be/data/v2/csv/pokemon_forms.csv), including defaults | 1,529 / 1,579 | 1,529 / 1,579 |
| Female keys including alternate IDs | 107 | 106 |

The same 50 named forms lack dedicated fronts in both palettes. These include 19 patterns each for Scatterbug and Spewpa, four ride forms each for Koraidon and Miraidon, Sandy and Trash Mothim, Artisan Poltchageist and Masterpiece Sinistcha. Shiny female Mega Venusaur uses the gender-neutral shiny. Female Oinkologne resolves through its alternate ID. The extra shiny-only Floette filename `670-eternalflower` is separate from the paired `eternal` form.

There are 3,281 source PNGs after excluding eggs, substitute and ID zero, with 3,155 distinct image payloads. Forms use lower-case suffixes such as `attack`, `mega-y` and `alola`. Numeric alternate IDs map to their National species. Unknown forms retain the placeholder. The installed collection covers later species independently of save-format support. The in-app Pokédex still reflects the selected save.

Run `DEXARIUM_TEST_SPRITES="$HOME/.dexarium/sprites" dotnet test tests/Dexarium.Integration.Tests --filter FullyQualifiedName~Sprite` to exercise the installed pack. The installed-pack test skips when the variable is absent.

## Bundled fallback

Only the project’s original transparent 16×16 pixel placeholder is bundled (GPL-3.0-or-later). Its [manifest](../assets/sprites/manifest.json) includes the SHA-256, creator and version. No external artwork is downloaded at runtime. The following measurements count paths, not visual quality or ownership.

## Candidate audit

- [PokeAPI sprites](https://github.com/PokeAPI/sprites/tree/d7b009d97244ac1454f6ef44ed808ad5b9f8edab/sprites/pokemon/versions/generation-v/black-white) uses **sprites/pokemon/versions/generation-v/black-white/**. The recursive repository listing was truncated. A separate [Black/White subtree request](https://api.github.com/repos/PokeAPI/sprites/git/trees/291eade958cd62a0a74630ab2fc7923efb85fd2a?recursive=1) showed static PNGs for every base ID 1–1025 in root, shiny/, back/ and back/shiny/. Those directories contained 1540, 1540, 1547 and 1546 PNGs respectively. Female subdirectories contained 105, 103, 103 and 104. Coverage is asymmetric.
- Cross-checking [PokeAPI Pokémon identifiers](https://github.com/PokeAPI/pokeapi/blob/master/data/v2/csv/pokemon.csv), 318 of 326 alternate IDs above 10000 had all four files. The eight gaps were four movement forms each of Koraidon and Miraidon. Name-based groups with all four files included 97 matching -mega, 20 -alola, 20 -galar, 16 -hisui and 4 -paldea. Deoxys Attack was present. These are counts against that dataset, not a guarantee for later releases. Form IDs differ from species IDs. [The image copyright statement](https://github.com/PokeAPI/sprites/blob/d7b009d97244ac1454f6ef44ed808ad5b9f8edab/LICENCE.txt) and contributor permissions do not establish downstream redistribution for Dexarium.
- [Smogon](https://github.com/smogon/sprites/tree/9519e66d5cf998fe4453144cf5119c28113234a2/src) includes 3327 PNGs directly under src/sprites/gen5. A strong visual candidate, with separate naming conventions. No blanket permission established.
- [PokéSprite](https://github.com/msikma/pokesprite/tree/c5aaa610ff2acdf7fd8e2dccd181bca8be9fcb3e) provides box art including 1332 regular and 1333 shiny PNGs directly in the Gen 8 folders. Its MIT project label does not settle rights to game-derived artwork. Box icons also differ from the preferred battle style.

## Local pack contract

Install only artwork you may use. Put manifest.json and flat, nonsymlink PNG files in ~/.dexarium/sprites/ and restart. Copy the bundled manifest structure with a positive Species, unique Id, optional Form string and a separate Gender string (null or omitted for neutral assets), boolean Shiny, Orientation Front or Back, basename Path, Source, Creator when known, License or permission statement, Version and uppercase Sha256. Compute with shasum -a 256 and uppercase the digest. Use one consistent Black/White-inspired style. Historical mode is deferred.

Catalog caches PNG bytes by species/form/shiny/orientation/gender. Each tuple must be unique. Bank requests a front image with the observed keys. If a gender-specific asset is absent, lookup tries the neutral entry for the same form, shiny flag and orientation. The view caches decoded images by digest. Neither lookup uses the source game. Missing keys use the placeholder. Invalid pack entries disable the pack with a Settings message. Maximum 512×512, 1 MiB per PNG and 128 MiB total compressed asset bytes. The renderer uses transparent images, uniform integer enlargement and interpolation None. The native smoke test checks exact 3× blocks and transparency. Replacing a pack requires restart.

## Task 004 · interface assets

The original Dexarium pixel mark, cartridge icons, sidebar symbols, landscape and specimen field are interface artwork under the project license. Design.cs draws the ten-cell glyphs and specimen grid. Landscape.cs draws the shoreline in two-point steps. The Apple icon in assets/interface/Dexarium.icns renders the same mark at Finder sizes. Silkscreen Regular is an unmodified [Google Fonts download](https://github.com/google/fonts/tree/main/ofl/silkscreen) under [OFL 1.1](../notices/Silkscreen-OFL.txt). None of these assets substitutes a species illustration.

The analyzer passes species, form and shiny state to Workspace.Sprite. The Pokédex requests the canonical regular front image by species. Both go through ISpriteCatalog. Bitmap interpolation is None with aliased image edges. Small PNGs enlarge in integer steps. Oversize art fits proportionally inside its viewport and can require downsampling. Screenshots use the catalog fallback because the review machine has no approved local pack. No Pokémon artwork was added.


## Generation I–VII resolver audit

The [resolution audit](SPRITE_RESOLUTION_AUDIT.md) records the pinned-engine comparison and remaining limits. Reproduce it offline with an installed pack.

```sh
dotnet run --project tools/Dexarium.SpriteAudit -- "$HOME/.dexarium/sprites" docs/SPRITE_RESOLUTION_AUDIT.md
```

Entity form keys use PKHeX's own generation context. SpriteNames centralizes species-specific spellings and explicit cosmetic aliases. The catalog tries exact custom-pack keys first, then canonical aliases with the same shiny flag and orientation. Gender-specific assets fall back only to neutral artwork for that form. Ambiguous numeric forms retain the placeholder.

Bank display forms are derived from representation bytes and cached by content hash and format for the current collection graph. They update the view only. Representation attributes, binary data and archives remain unchanged. Saves and Inspector consume observed keys, while Pokédex consumes registry keys. All use the same offline catalog and digest-based bitmap cache.

Scatterbug/Spewpa patterns and Mothim cloaks use visually identical artwork without collapsing their observed form identities. Back artwork is outside the installed front pack. Historical forms omitted by the National registry can render from actual entities, but this task does not migrate collection identities. Visual acceptance remains a manual check. Inspect Togedemaru Totem, Gen VI cosplay Pikachu, Gen VII cap Pikachu and female Meowstic in Saves, Bank and Inspector, then compare the available corresponding Pokédex forms. Expect matching form artwork and crisp transparent sprites.
