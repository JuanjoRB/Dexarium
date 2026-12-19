# Generation III Save Support: Consolidated Research Report

**Repositories:** [PKHeX](https://github.com/kwsch/PKHeX) and [PKMDS-Blazor](https://github.com/codemonkey85/PKMDS-Blazor)  
**Scope:** Ruby, Sapphire, Emerald, FireRed, LeafGreen (RSE/FRLG).  
**Evidence:** **Verified** means directly inspected source; **partially verified** means supporting source exists but the implementation was not fully traced; **unverified** means further inspection or testing is needed. This report consolidates prior research, without new source inspection.

## Executive summary

PKHeX.Core provides the foundational Generation III save implementation: game-specific `SAV3` subclasses, `PK3` entities, sector reconstruction, checksums, redundant save handling, and party/PC slot APIs. PKMDS-Blazor uses PKHeX.Core and has application and test projects. Key remaining gaps are PKMDS's exact save-writing workflow, fixture-level regression coverage, and in-game RSE/FRLG trade restrictions.

## 1. Relevant classes and APIs

All paths are relative to their respective repository roots.

| Path | Class/component | Role | Status |
|---|---|---|---|
| `PKHeX.Core/Saves/SaveFile.cs` | `SaveFile` | Shared save and Pokémon slot APIs | Verified |
| `PKHeX.Core/Saves/SAV3.cs` | `SAV3` | Common GBA save implementation | Verified |
| `PKHeX.Core/Saves/SAV3RS.cs` | `SAV3RS` | Ruby/Sapphire | Verified |
| `PKHeX.Core/Saves/SAV3E.cs` | `SAV3E` | Emerald | Verified |
| `PKHeX.Core/Saves/SAV3FRLG.cs` | `SAV3FRLG` | FireRed/LeafGreen | Verified |
| `PKHeX.Core/Saves/SAV3RSBox.cs` | `SAV3RSBox` | Pokémon Box | Partially verified |
| `PKHeX.Core/Saves/SAV3Colosseum.cs` | `SAV3Colosseum` | Colosseum | Partially verified |
| `PKHeX.Core/Saves/SAV3XD.cs` | `SAV3XD` | XD | Partially verified |
| `PKHeX.Core/PKM/PK3.cs` | `PK3 : G3PKM, ISanityChecksum` | GBA Pokémon entity | Verified |
| `PKHeX.Core/PKM/CK3.cs` | `CK3` | Colosseum entity | Partially verified |
| `PKHeX.Core/PKM/XK3.cs` | `XK3` | XD entity | Partially verified |
| `PKHeX.Core/Saves/Util/SaveUtil.cs` | `SaveUtil` | Save-size and identification utilities | Partially verified |
| `PKHeX.Core/Saves/Util/Checksums.cs` | `Checksums` | Checksum functions | Verified for Gen III call site |
| `PKHeX.Core/Saves/Substructures/Gen3/RTC3.cs` | `RTC3` | RTC structure | Verified |
| `PKHeX.Core/Saves/Substructures/Gen3/SAV3BlockDetection.cs` | `SAV3BlockDetection` | Footer comparison | Partially verified |

`SAV3` exposes `SmallBuffer`, `LargeBuffer`, `StorageBuffer`, their corresponding logical spans, `SmallBlock` and `LargeBlock`, and language/daycare/box metadata interfaces. Its logical blocks are reconstructed from physical sectors.

**Game-specific blocks:**
- `SAV3RS`: `SaveBlock3SmallRS`, `SaveBlock3LargeRS`, `PlayerBag3RS`; daycare RNG state `ushort`.
- `SAV3E`: `SaveBlock3SmallE`, `SaveBlock3LargeE`, `PlayerBag3E`; daycare RNG state `uint`.
- `SAV3FRLG`: `SaveBlock3SmallFRLG`, `SaveBlock3LargeFRLG`, `PlayerBag3FRLG`; `ResetPersonal(GameVersion)` selects FR/LG personal data.

## 2. Save identification, sectors, and checksums

### Physical layout (verified)

| Property | Value |
|---|---|
| Sector size | `0x1000` bytes |
| Used/checksummed main-sector data | `0xF80` bytes |
| Main sectors per copy | 14 |
| Main save copies | 2 |
| Main copy size | `0xE000` bytes |
| Additional sectors | 4 |
| Standard raw layout | `0x20000` bytes |
| Sector ID offset | `0xFF4` |
| Main-sector checksum offset | `0xFF6` |

`SAV3.ReadSectors(...)` and `GetStructureChunk(short id)` reconstruct the small block (sector 0), large block (sectors 1–4), and PC storage (sectors 5–13) using sector IDs rather than physical ordering. Extra sectors hold supplementary records such as Hall of Fame data.

`SAV3.SetSlotChecksums()` calculates a sector checksum using:

```csharp
ushort chk = Checksums.CheckSum32(sector[..SIZE_SECTOR_USED]);
```

It writes the result as a little-endian `ushort` at `0xFF6`. **This is not `CRC16_CCITT`.** The internal arithmetic of `Checksums.CheckSum32` was not separately traced in the research.

### Active and redundant copies

- `IsAllMainSectorsPresent(...)` checks that all 14 sector IDs exist.
- `GetActiveSlot(...)` handles half-size saves, prefers a complete copy if only one is complete, and calls `SAV3BlockDetection.CompareFooters(...)` if both are complete.
- **Unverified:** exact footer/save-index comparison and every corruption fallback. Sector completeness does not itself establish checksum validity.
- Normal `SaveFile.Write()` / `SAV3.GetFinalData()` export updates the active copy and checksums.
- `SAV3.WriteBothSaveSlots(Span<byte> data)` explicitly updates both copies.
- `ChecksumsValid`, `ChecksumInfo`, `SetChecksums()`, `SetSlotChecksums(...)`, `IsSectorValid(...)`, and `IsSectorValidExtra(...)` are relevant checksum APIs.

Automatic game identification is **partially verified**. Relevant members include `SaveUtil`, `SAV3.IsMisconfiguredSize`, `SAV3.IsVirtualConsoleFileName(string)`, and `ForceLoad(GameVersion)`. The full R/S/E/FR/LG byte-level detection decision tree was not traced.

## 3. Party and PC Pokémon read/write

### Party (verified)

From `SaveFile.cs`:

```csharp
GetPartySlotAtIndex(int index)
SetPartySlotAtIndex(PKM pk, int index, EntityImportSettings settings = default)
```

Also: `PartyData`, `PartyCount`, `DeletePartySlot(int slot)`. Party capacity is six. `SAV3` uses `LargeBlock.PartyBuffer`, with offsets based on `SIZE_PARTY * slot`. Slot writes validate indexes and can update party count.

### PC (verified)

```csharp
GetBoxSlotAtIndex(int box, int slot)
GetBoxSlotAtIndex(int index)
SetBoxSlotAtIndex(PKM pk, int box, int slot,
                  EntityImportSettings settings = default)
```

Also: `GetBoxData`, `SetBoxData`, `GetPCBinary`, `SetPCBinary`, `GetBoxBinary`, `SetBoxBinary`.

There are **14 boxes × 30 slots = 420 PC slots**. The logical storage slot offset is:

```csharp
4 + (SIZE_STORED * box * 30)
```

`Storage[0]` stores the current box index. Binary import routes Pokémon through decoding and slot-writing logic, not necessarily a raw byte copy.

`EntityImportSettings` can affect Pokémon, Pokédex, and record updates. In particular, `SAV3.SetDex(PKM pk)` can set seen/caught flags and record PIDs for newly encountered Unown/Spinda. A slot write can therefore change bytes elsewhere in the save.

## 4. `PK3` entity format and editing requirements

`PK3` uses `EntityContext.Gen3`, with distinct `SIZE_PARTY` and `SIZE_STORED` representations. Its constructor conditionally decrypts using `PokeCrypto.DecryptIfEncrypted3(...)`.

| Field | Member | Offset |
|---|---|---|
| Personality | `PID` | `0x00` |
| Combined trainer ID | `ID32` | `0x04` |
| Trainer ID | `TID16` | `0x04` |
| Secret ID | `SID16` | `0x06` |
| Nickname bytes | `NicknameTrash` | `0x08` |
| Language | `Language` | `0x12` |
| Bad Egg / has-species / egg flags | `FlagIsBadEgg`, `FlagHasSpecies`, `FlagIsEgg` | `0x13` |
| Original Trainer name | `OriginalTrainerTrash` | `0x14` |
| Markings | `MarkingValue` | `0x1B` |
| Entity checksum | `Checksum` | `0x1C` |
| Sanity | `Sanity` | `0x1E` |
| Internal species | `SpeciesInternal` | `0x20` |

**Serialization pitfalls (verified):**
- `PK3.Clone()` avoids reconstructing decrypted bytes via the ordinary constructor because invalid checksums can cause encryption detection to reshuffle data incorrectly.
- Party and stored representations have different lengths and handling.
- `SAV3.SetPartyValues()` normalizes non-mail `HeldMailID`: party `0xFF`, PC `0x00`.
- Nicknames and trainer names use `StringConverter3.GetString(...)` / `SetString(...)`, not UTF-8/UTF-16. Trainer-name limits are seven international or five Japanese characters; nickname limit is ten.
- Emerald and FRLG use security-key XOR for money and coins. Raw byte edits can corrupt their apparent values.
- FRLG constructor logic can repair a known Pokédex overflow corruption condition, meaning some load/export operations may not be byte-neutral.
- `SAV3.SetDaycareOccupied(...)` contains a TODO; not every daycare mutation API is complete.

**Partially verified:** PID-dependent nature, gender, ability, shininess, and encounter PID/IV legality requirements are important, but the specific legality and RNG implementations were not fully inspected.

## 5. RTC and emulator formats

### RTC (verified)

`RTC3` is an eight-byte structure:

| Field | Offset | Type |
|---|---|---|
| `Day` | `0x00` | Little-endian `ushort` |
| `Hour` | `0x02` | `byte` |
| `Minute` | `0x03` | `byte` |
| `Second` | `0x04` | `byte` |
| Other bytes | `0x05–0x07` | Not exposed by named fields |

The last three bytes must not be assumed disposable. Ruby/Sapphire and Emerald expose RTC through game-specific small save blocks.

PKMDS-Blazor's [RTC editor issue #865](https://github.com/codemonkey85/PKMDS-Blazor/issues/865) was closed through PR #866, associated with commit `2ac7b8c`. This confirms the feature's repository history, **not** an independent audit of the current Razor component or export path.

### Emulator formats

`SAV3.GetActiveSlot()` recognizes `SaveUtil.SIZE_G3RAWHALF` as a half-size/misconfigured emulator FLASH save. In this case it selects the first copy, does not write a nonexistent second copy, and skips extra-sector checksum operations. `SAV3.Extension` returns `.sav`; certain FRLG Virtual Console-style filenames are recognized.

**Unverified:** exact `.srm`, `.dsv`, emulator-header, padding, RTC sidecar, and container-conversion support. An extension alone is insufficient proof of compatibility.

## 6. RSE/FRLG trading restrictions

**Unverified in the inspected source.** The game-specific save classes expose National Pokédex state and progression-related flags, but do not by themselves establish the full link-trading rules.

Outstanding questions:
- FRLG National Pokédex/postgame prerequisites for Hoenn trading.
- Ruby/Sapphire/Emerald progression differences.
- Game-side species or move restrictions.
- Whether a Pokémon is representable as `PK3`, writable into a save, and legally tradable through the games.

These are three distinct compatibility questions. No definitive trade-eligibility matrix is claimed here.

## 7. PKMDS-Blazor integration and tests

Identified project locations:

- `Pkmds.Core/`, including `Extensions/` and `Utilities/`.
- `Pkmds.Rcl/` for Razor components.
- `Pkmds.Web/` for the web application.
- `Pkmds.Tests/` for tests.
- `TestFiles/` for sample files.

PKMDS uses PKHeX.Core and includes generation-aware editing utilities. **Not yet verified:** the exact application methods committing Gen III party/PC edits, whether every path uses `SetPartySlotAtIndex` / `SetBoxSlotAtIndex`, how export handles redundant copies, and how checksum warnings are surfaced.

The test-project and fixture-directory locations are identified, but **exact Generation III fixture filenames and existing test methods remain unverified**.

### Proposed regression matrix (not verified existing tests)

| Test | Expected check |
|---|---|
| R/S/E/FR/LG imports | Correct game and save class |
| Rotated sectors | Correct logical reconstruction |
| Missing/corrupt sectors | Detection and safe fallback |
| Redundant copies | Correct active selection and optional dual write |
| Party round-trip | Preserve party-only fields |
| PC round-trip | Preserve stored entity data |
| Party-to-PC | Normalize mail and representation-specific fields |
| Invalid entity checksum | Avoid unintended reshuffling |
| Japanese strings | Correct encoding and trash-byte preservation |
| RTC round-trip | Preserve all eight RTC bytes |
| Half-size emulator save | No second-copy or extra-sector overwrite |
| No-op export | Explain any intentional changed bytes |
| Pokédex update | Expected seen/caught/PID side effects |
| FRLG corruption repair | Known repair behavior accounted for |

## 8. Consolidated risks

| Risk | Evidence status |
|---|---|
| Physical sector order differs from logical block order | Verified |
| Wrong checksum function or region | Verified |
| Incorrect redundant-copy handling | Verified |
| Losing supplementary sectors | Verified architectural risk |
| Decrypted/encrypted `PK3` confusion | Verified |
| Party/PC format and mail-ID mismatch | Verified |
| Wrong Gen III character encoding | Verified |
| Security-key XOR not applied | Verified |
| Pokédex side effects during import | Verified |
| FRLG load-time repair affecting no-op output | Verified |
| Losing unexposed RTC bytes | Verified risk |
| Emulator container conversion | Unverified |
| PID/IV encounter legality | Partially verified |
| Game-side trade restrictions | Unverified |
| PKMDS application-level write/export behavior | Unverified |
| Exact existing regression coverage | Unverified |

## 9. Source references

### PKHeX

- [SaveFile.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SaveFile.cs)
- [SAV3.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV3.cs)
- [SAV3RS.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV3RS.cs)
- [SAV3E.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV3E.cs)
- [SAV3FRLG.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV3FRLG.cs)
- [PK3.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/PK3.cs)
- [SaveUtil.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Util/SaveUtil.cs)
- [Checksums.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Util/Checksums.cs)
- [RTC3.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Substructures/Gen3/RTC3.cs)
- [SAV3BlockDetection.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Substructures/Gen3/SAV3BlockDetection.cs)
- [Tests](https://github.com/kwsch/PKHeX/tree/master/Tests)

### PKMDS-Blazor

- [Pkmds.Core](https://github.com/codemonkey85/PKMDS-Blazor/tree/main/Pkmds.Core)
- [Pkmds.Rcl](https://github.com/codemonkey85/PKMDS-Blazor/tree/main/Pkmds.Rcl)
- [Pkmds.Tests](https://github.com/codemonkey85/PKMDS-Blazor/tree/main/Pkmds.Tests)
- [TestFiles](https://github.com/codemonkey85/PKMDS-Blazor/tree/main/TestFiles)
- [RTC editor issue #865](https://github.com/codemonkey85/PKMDS-Blazor/issues/865)

## 10. Final assessment

**Confirmed:** PKHeX.Core already contains the core Generation III save and Pokémon serialization machinery, including RSE/FRLG classes, sector/checksum handling, party/PC APIs, and RTC representation. PKMDS-Blazor integrates PKHeX.Core and has Gen III-specific feature work.

**Highest-priority remaining verification:**
1. Trace PKMDS's actual party/PC edit and export methods.
2. Inventory Gen III fixtures and regression tests in both repositories.
3. Trace `SAV3BlockDetection.CompareFooters()` and the full automatic save-identification path.
4. Validate emulator container/RTC sidecar behavior with real fixtures.
5. Establish RSE/FRLG trade restrictions from game-side logic or authoritative game documentation.

No code was implemented or modified.
