# Generation IV Save Support: Source Research Report

**Repositories:** [PKHeX](https://github.com/kwsch/PKHeX) (`master`) and [PKMDS-Blazor](https://github.com/codemonkey85/PKMDS-Blazor) (`main`)  
**Scope:** Diamond, Pearl, Platinum, HeartGold, SoulSilver (DPPt/HGSS), plus Generation III → IV Pal Park migration.  
**Evidence:** **Verified** = inspected C# source; **Partially verified** = relevant source identified but behavior not fully traced; **Unverified** = needs source inspection, authoritative game-side evidence, or tests. This report reproduces the prior research; no new verification was performed.

## 1. Executive summary

PKHeX.Core implements Generation IV through `SAV4`, game-specific subclasses, `PK4`, block checksums, redundant block selection, and shared party/PC APIs. It also recognizes DeSmuME `.dsv` containers and provides `PK3.ConvertToPK4()` for Pal Park-style entity migration.

**Key preservation issue:** The active general and Pokémon-storage blocks can come from **different** `0x40000` save partitions. Never assume one whole partition is the active save.

## 2. Save classes and architecture

| Source path | Class | Role | Status |
|---|---|---|---|
| `PKHeX.Core/Saves/SaveFile.cs` | `SaveFile` | Shared save/slot API | Verified |
| `PKHeX.Core/Saves/SAV4.cs` | `SAV4` | Common Generation IV save logic | Verified |
| `PKHeX.Core/Saves/SAV4Sinnoh.cs` | `SAV4Sinnoh` | Shared Sinnoh functionality | Partially verified |
| `PKHeX.Core/Saves/SAV4DP.cs` | `SAV4DP` | Diamond/Pearl | Verified |
| `PKHeX.Core/Saves/SAV4Pt.cs` | `SAV4Pt` | Platinum | Partially verified |
| `PKHeX.Core/Saves/SAV4HGSS.cs` | `SAV4HGSS` | HeartGold/SoulSilver | Partially verified |
| `PKHeX.Core/PKM/PK4.cs` | `PK4 : G4PKM` | Generation IV entity | Verified |
| `PKHeX.Core/PKM/Util/PokeCrypto.cs` | `PokeCrypto` | Entity encryption/decryption | Verified |

Inheritance: `SaveFile → SAV4 → SAV4Sinnoh → SAV4DP/SAV4Pt`; `SAV4HGSS` derives directly from `SAV4`.

`SAV4` implements `IEventFlag37`, `IDaycareStorage`, `IDaycareRandomState<uint>`, `IDaycareExperience`, `IDaycareEggState`, and `IMysteryGiftStorageProvider`.

Its buffers include `GeneralBuffer`, `StorageBuffer`, `BackupGeneralBuffer`, and `BackupStorageBuffer`; `PartyBuffer` maps to `General`, while `BoxBuffer` maps to `Storage`.

For Diamond/Pearl, `SAV4DP` defines:

```csharp
GeneralSize = 0xC100;
StorageSize = 0x121E0;
```

Relevant DP offsets include `Party = 0x98`, `PokeDex = 0x12DC`, `DaycareOffset = 0x141C`, and `OffsetMystery = 0xA6D0`. Complete Pt/HGSS offsets were not extracted.

## 3. Save identification and redundant blocks

`SAV4` defines `PartitionSize = 0x40000`, giving a standard raw save size of **`0x80000` bytes** (512 KiB).

The constructor selects the active general and storage blocks **independently**:

```csharp
var GeneralBlockPosition = GetActiveBlock(Data, 0, gSize);
var StorageBlockPosition = GetActiveBlock(Data, sStart, sSize);
```

`GetActiveBlock()` locates a footer at `begin + length - 0x14`, then invokes:

```csharp
SAV4BlockDetection.CompareFooters(data, offset, offset + PartitionSize);
```

**Verified:** independent block selection and footer-comparison call. **Partially verified:** the comparison algorithm, counter ordering, and invalid-block fallback inside `SAV4BlockDetection`.

Additional blocks use `ExtraBlocks` and `GetActiveExtraBlock(...)`, including Hall of Fame and, in applicable games, Battle Hall or battle-video data.

## 4. Checksums

`SAV4.CalcBlockChecksum(...)` uses **CRC16-CCITT**, excluding the game-specific footer:

```csharp
private ushort CalcBlockChecksum(ReadOnlySpan<byte> data)
    => Checksums.CRC16_CCITT(data[..^FooterSize]);
```

The saved checksum is a little-endian `ushort` at `data[^2..]`.

Relevant APIs:

- `SetChecksums()`
- `CalcBlockChecksum(...)`
- `GetBlockChecksumValid(...)`
- `ChecksumsValid`
- `ChecksumInfo`

`SetChecksums()` updates active general/storage blocks, initialized backup blocks, and extra blocks in both partitions. Backup initialization is checked through magic values. **Updating backup checksums does not imply copying active data into backups.**

## 5. Raw `.sav` versus DeSmuME `.dsv`

Source: `PKHeX.Core/Saves/Util/Recognition/SaveHandlerDeSmuME.cs` (`SaveHandlerDeSmuME : ISaveHandler`).

```csharp
private const int sizeFooter = 0x7A;
private const int RealSize = SaveUtil.SIZE_G4RAW;
private const int ExpectedSize = RealSize + sizeFooter;
```

The handler recognizes the trailing signature `|-DESMUME SAVE-|` and splits the input into `input[..RealSize]` and `input[RealSize..]`.

| Property | Raw `.sav` | DeSmuME `.dsv` |
|---|---|---|
| Core save bytes | `0x80000` | `0x80000` |
| Container footer | None | `0x7A` |
| Total length | `0x80000` | `0x8007A` |
| Signature | Not required | `|-DESMUME SAVE-|` |

**Verified:** recognition and footer separation. **Partially verified:** complete export/footer restoration lifecycle. The `.dsv` container footer is distinct from Gen IV internal block footers.

## 6. `.pk4` / `.ek4` serialization

`PK4` uses `EntityContext.Gen4` and separate entity lengths defined by `PokeCrypto`:

| Representation | Size |
|---|---:|
| Stored | 136 bytes (`SIZE_4STORED`) |
| Party | 236 bytes (`SIZE_4PARTY`) |
| Encrypted block | 32 bytes (`SIZE_4BLOCK`) |

`PK4(Memory<byte> data)` calls `DecryptParty(...)`, which invokes `PokeCrypto.DecryptIfEncrypted45(data.Span)` and expands stored-size data to a party-size in-memory buffer. Relevant encryption routine: `PokeCrypto.EncryptArray45(...)`.

**Verified:** sizes and conditional decryption. **Partially verified:** complete `.ek4` extension detection, output selection, and byte-for-byte round-trip behavior. Do not infer encryption state solely from an extension.

## 7. Generation IV-specific attributes

Verified `PK4.cs` offsets:

| Attribute | Member | Offset |
|---|---|---|
| PID | `PID` | `0x00` |
| Sanity | `Sanity` | `0x04` |
| Checksum | `Checksum` | `0x06` |
| Species | `Species` | `0x08` |
| Held item | `HeldItem` | `0x0A` |
| Trainer/secret IDs | `TID16`, `SID16` | `0x0C`, `0x0E` |
| Experience | `EXP` | `0x10` |
| Friendship | `OriginalTrainerFriendship` | `0x14` |
| Ability | `Ability` | `0x15` |
| Markings/language | `MarkingValue`, `Language` | `0x16`, `0x17` |
| EVs | `EV_HP` through `EV_SPD` | `0x18–0x1D` |
| Contest values | `ContestCool` through `ContestSheen` | `0x1E–0x23` |
| Moves | `Move1` through `Move4` | `0x28–0x2E` |
| PP | `Move1_PP` through `Move4_PP` | `0x30–0x33` |
| PP Ups | `Move1_PPUps` through `Move4_PPUps` | `0x34–0x37` |
| Packed IVs | `IV32` | `0x38` |
| Fateful encounter | `FatefulEncounter` | `0x40`, bit 0 |
| Gender | `Gender` | `0x40`, bits 1–2 |
| Form | `Form` | `0x40`, bits 3–7 |
| Shiny Leaf | `ShinyLeaf` | `0x41` |
| Extended egg location | `EggLocationExtended` | `0x44` |

`IV32` also stores egg and nickname flags in its upper two bits. Packed-bit writes must preserve unrelated flags. Ribbons occupy multiple regions; game-specific location and form rules need separate validation. `PK4.PersonalInfo` uses HGSS form-aware personal data.

## 8. Party and PC access

Generation IV uses the shared `SaveFile` APIs:

```csharp
GetPartySlotAtIndex(int index)
SetPartySlotAtIndex(PKM pk, int index,
                    EntityImportSettings settings = default)
GetBoxSlotAtIndex(int box, int slot)
SetBoxSlotAtIndex(PKM pk, int box, int slot,
                  EntityImportSettings settings = default)
```

`SAV4` defines `BlankPKM = new PK4()`, `PKMType = typeof(PK4)`, `SIZE_PARTY = 236`, `SIZE_STORED = 136`, and `BoxCount = 18`. At 30 slots per box, this is **540 PC slots**.

**Verified:** shared API and buffer mapping. **Partially verified:** every game-specific offset, normalization side effect, and PKMDS invocation path.

## 9. DPPt and HGSS compatibility

**Verified:** DPPt and HGSS share `PK4`, the `SAV4` base, Gen IV crypto, and slot APIs. Their save layouts, personal tables, events, inventory, locations, and supplementary blocks differ.

`Zukan4` is the relevant Pokédex implementation, with gender/form tracking; HGSS additionally has language-related Pokédex data. The full cross-game trade/form/item/location compatibility matrix was **not** verified from game-side rules.

**Do not conflate:** common `PK4` representation, writable target-save data, and in-game trade eligibility.

## 10. Generation III → IV Pal Park migration

Source: `PKHeX.Core/PKM/PK3.cs`, method `public PK4 ConvertToPK4()`.

**Verified conversions and side effects:**

- Copies PID, species, trainer IDs, EVs/IVs, experience, moves, ability, Pokérus, origin game, ball, contest values, and applicable ribbons.
- Sets `MetLocation = Locations.Transfer3` (Pal Park), `MetDate = EncounterDate.GetDateNDS()`, and `MetLevel = CurrentLevel`.
- Sets friendship to 70 and derives gender from species/PID.
- Keeps only lower four marking bits; clears upper two IV flag bits.
- Uses `StringConverter345.TransferGlyphs34(...)` and trash-byte handling for nickname and OT name.
- Converts items via `ItemConverter.GetItemFuture3(...)` and retains only items passing `ItemConverter.IsItemTransferable34(...)`.
- Removes HM moves using `PersonalInfo3.MachineMovesHidden`, then calls `FixMoves()`, `HealPP()`, and `RefreshChecksum()`.
- Resulting entity is not an egg; egg-related conversion handling exists, but unhatched eggs are not eligible for actual Pal Park transfer.

**Verified:** `ConvertToPK4()` is a lossy, deliberate transformation, not raw serialization. **Unverified:** complete game-side Pal Park progression, daily-limit, and species restrictions. The converter's behavior does not itself establish in-game transfer eligibility.

## 11. PKMDS-Blazor implementation and test coverage

Identified repository locations:

- `Pkmds.Core/` and `Pkmds.Core/Extensions/`: reusable PKHeX.Core utilities.
- `Pkmds.Rcl/`: Razor UI components.
- `Pkmds.Web/`: application host.
- `Pkmds.Tests/`: tests.
- `TestFiles/`: fixtures.

**Verified:** PKMDS depends on PKHeX.Core and has generation-aware helpers. **Unverified:** exact Gen IV save import/export and slot-commit classes/methods, `.dsv` footer restoration in PKMDS, and whether migration calls `PK3.ConvertToPK4()` directly or uses `EntityConverter`.

**Fixture limitation:** Test projects and fixture directories were identified, but exact Gen IV filenames, test classes, and assertions were not confirmed.

### Proposed regression tests (not claims of existing coverage)

| Scenario | Assertion |
|---|---|
| DP/Pt/HGSS import | Correct save class and offsets |
| Raw `.sav` round-trip | Preserve raw structure |
| `.dsv` round-trip | Preserve `0x7A` footer |
| Split active blocks | Select general/storage independently |
| Damaged backup | Correct fallback and diagnostics |
| CRC16 | Correct footer-excluded checksum |
| `.pk4` / `.ek4` | Correct encryption-state handling |
| Party/PC round-trip | Preserve 236/136-byte semantics |
| Cross-game PK4 | Preserve valid game-specific fields |
| Pal Park conversion | Correct met data, items, HMs, PP, text |
| Additional blocks | Preserve Hall of Fame and other data |
| No-op export | Explain every intentional byte change |

## 12. Preservation pitfalls

| Pitfall | Evidence |
|---|---|
| Treating one whole partition as active | Verified risk: general/storage select independently |
| Wrong checksum region | Verified: CRC16-CCITT excludes footer |
| Replacing backups while updating checksums | Verified architectural risk |
| Losing supplementary blocks | Verified architectural risk |
| Dropping DeSmuME footer | Verified format risk |
| Mixing stored/party entity lengths | Verified |
| Incorrect encryption-state assumptions | Verified architectural risk |
| Overwriting packed IV/egg/nickname bits | Verified |
| Overwriting shared form/gender/fateful bits | Verified |
| Treating Pal Park as lossless | Verified false |
| Mishandling Gen III → IV strings, HMs, or items | Verified |
| Incorrect cross-game locations/forms | Partially verified |
| PKMDS export preserving `.dsv` | Unverified |
| Existing Gen IV regression coverage | Unverified |

## 13. Source references

### PKHeX.Core

1. [SAV4.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV4.cs)
2. [SAV4Sinnoh.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV4Sinnoh.cs)
3. [SAV4DP.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV4DP.cs)
4. [SAV4Pt.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV4Pt.cs)
5. [SAV4HGSS.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV4HGSS.cs)
6. [PK4.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/PK4.cs)
7. [PK3.cs, `ConvertToPK4()`](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/PK3.cs)
8. [PokeCrypto.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/Util/PokeCrypto.cs)
9. [SaveUtil.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Util/SaveUtil.cs)
10. [SaveHandlerDeSmuME.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Util/Recognition/SaveHandlerDeSmuME.cs)
11. [SaveFile.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SaveFile.cs)
12. [Tests](https://github.com/kwsch/PKHeX/tree/master/Tests)

### PKMDS-Blazor

13. [Pkmds.Core](https://github.com/codemonkey85/PKMDS-Blazor/tree/main/Pkmds.Core)
14. [Pkmds.Rcl](https://github.com/codemonkey85/PKMDS-Blazor/tree/main/Pkmds.Rcl)
15. [Pkmds.Tests](https://github.com/codemonkey85/PKMDS-Blazor/tree/main/Pkmds.Tests)
16. [TestFiles](https://github.com/codemonkey85/PKMDS-Blazor/tree/main/TestFiles)
17. [Generation-aware Pokédex issue #414](https://github.com/codemonkey85/PKMDS-Blazor/issues/414)

## 14. Final assessment

**Confirmed:** PKHeX.Core has foundational Gen IV support for DPPt/HGSS, split redundant blocks, CRC16 checksums, `.dsv` recognition, `PK4` serialization, party/PC APIs, and Gen III → IV conversion.

**Highest-priority remaining verification:** `SAV4BlockDetection.CompareFooters()`; full Pt/HGSS layouts; `.ek4` and `.dsv` export behavior; concrete PKMDS Gen IV edit/export methods; actual fixture/test inventory; and game-side trading/Pal Park restrictions.

**No implementation or repository modifications were performed.**
