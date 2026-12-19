# PKHeX.Core Generation VI source research

**Scope:** Pokémon X/Y and Omega Ruby/Alpha Sapphire. **Status:** source-index-backed preliminary audit, not a complete checkout or runtime validation. **Legend:** **Verified** = observed declaration or official repository statement; **Partial** = path confirmed but full implementation not traced; **Unverified** = proposed test or investigation, not an asserted capability.

## Save adapters and editing APIs

| Exact source path | Finding | Status |
|---|---|---|
| `PKHeX.Core/Saves/SAV6.cs` | Shared Generation VI save base exists. | Verified path; methods not traced |
| `PKHeX.Core/Saves/SAV6XY.cs` | `public sealed class SAV6XY : SAV6`; constructors `SAV6XY(byte[] data)` and `SAV6XY()`; initializes `SaveBlockAccessor6XY(this)` and `Initialize()`; blank constructor calls `ClearBoxes()`. | Verified |
| `PKHeX.Core/Saves/SAV6AO.cs` | OR/AS-specific save class exists. | Verified path; methods not traced |
| `PKHeX.Core/Saves/Access/SaveBlockAccessor6XY.cs` | XY block accessor referenced by `SAV6XY`. | Verified reference |
| `PKHeX.Core/Saves/Access/SaveBlockAccessor6AO.cs` | OR/AS accessor is an inspection target. | Unverified exact path |

In `SAV6XY.Initialize()`, observed offsets: `Party = 0x14200`, `PSS = 0x05000`, `HoF = 0x19400`, `Box = 0x22600`, `JPEG = 0x57200`. The class exposes `Blocks`, `AllBlocks => Blocks.BlockInfo`, `Items`, `ItemInfo`, `GameTime`, `Situation`, `Played`, `Overworld`, `Status`, `Records`, and `EventWork`. It also overrides `Personal`, `HeldItems`, `MaxMoveID`, `MaxItemID`, `MaxAbilityID`, and `HasPokeDex`. Do not reuse these XY offsets for OR/AS without verification.

Source: [SAV6XY.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV6XY.cs).

## Checkpoint `main` and checksums

- **Verified:** The repository README lists save files named `main` and recommends save-data managers including Checkpoint. It says PKHeX expects save files not encrypted with console-specific keys. [README](https://github.com/kwsch/PKHeX).
- **Partial:** `SAV6XY(byte[] data)` accepts save bytes, but the exact Checkpoint `main` byte lengths, XY/ORAS recognition predicates, integrity checks, and write-back methods have **not** been verified. Inspect `PKHeX.Core/Saves/Util/SaveUtil.cs`, `SaveFinder.cs`, `SAV6.cs`, and the game-specific accessors.
- **Verified generic helper, not game-specific use:** `PKHeX.Core/Saves/Util/Checksums.cs` defines `Checksums.CRC16_CCITT(ReadOnlySpan<byte>)`. Do **not** assume this is the Gen VI block checksum algorithm without tracing its caller. [Checksums.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Util/Checksums.cs).
- **Preservation risk:** Incorrect block checksum tables, secure-value handling, or writes outside changed blocks may make a save fail to load. Keep an untouched `main` backup and compare block bytes and checksums before and after edits.

## `.pk6` / `.ek6` and editable attributes

**Verified:** `PKHeX.Core/PKM/PK6.cs` defines `public sealed class PK6 : G6PKM` and implements ribbon, contest, geography, training, form-argument, memories, affection, and other interfaces. `PK6()` allocates `PokeCrypto.SIZE_6PARTY`; `PK6(Memory<byte> data)` calls a private `DecryptParty`, which uses `PokeCrypto.DecryptIfEncrypted67(data.Span)` and pads shorter data to party size. `Clone()` copies data. Observed properties: `EncryptionConstant` at `0x00`, `Sanity` at `0x04`, `Checksum` at `0x06`, `Species` at `0x08`, `HeldItem` at `0x0A`, `ID32`/`TID16` at `0x0C`, `SID16` at `0x0E`, and `EXP` at `0x10`. [PK6.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/PK6.cs).

**Not verified:** Exact `.pk6` versus `.ek6` export APIs, stored/party byte counts, re-encryption entry points, checksum regeneration, and extension-based interpretation. Trace `G6PKM`, `PokeCrypto`, and `PKM` before implementing a serializer. Never equate filename extension with verified encryption state.

## Forms, Mega Evolution, and trading

- **Verified data surface:** `PK6.PersonalInfo` resolves `PersonalTable.AO.GetFormEntry(Species, Form)` and `PK6` implements `IFormArgument`. This demonstrates form-aware data access, **not** that every form is valid in both games. [PK6.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/PK6.cs).
- **Unverified rules:** Mega Evolution eligibility, Mega Stones, temporary battle forms, XY-versus-ORAS form availability, trade-evolution triggers, held-item consumption, special trade restrictions, and version-specific compatibility were **not** traced to exact validators. Inspect `PKHeX.Core/Legality/`, `PKHeX.Core/PKM/Util/Conversion/FormConverter.cs`, and personal tables. Do not persist a transient Mega form solely because a `Form` field is writable.

## Generation V → VI migration

- **Verified architecture:** `PKHeX.Core/PKM/Util/Conversion/` contains `EntityConverter.cs`, `EntityConverterResult.cs`, and `TransporterLogic.cs`. The maintainer documents `EntityConverter.ConvertToType(PKM pk, Type destType, out EntityConverterResult result)` as a cross-generation conversion API. [Conversion directory](https://github.com/kwsch/PKHeX/tree/master/PKHeX.Core/PKM/Util/Conversion); [maintainer discussion](https://github.com/kwsch/PKHeX/discussions/4793).
- **Partial:** `TransporterLogic.cs` is a relevant inspection target for Pokémon Bank/Poké Transporter semantics, but the exact PK5→PK6 call chain and transformations have **not** been confirmed here.
- **Preservation risks / test targets:** nickname casing, origin markers, memories, met-location, moves, abilities, ribbons, handler information, and transfer eligibility. The repository maintainer notes that Bank changes capitalization for Gen V→VI+ in a historical discussion; verify current code before relying on that behavior. [Historical issue](https://github.com/kwsch/PKHeX/issues/2320).

## Proposed fixtures and assertions (not confirmed repository fixtures)

| Fixture | Purpose |
|---|---|
| `xy-checkpoint-main` | XY `main` detection, unchanged round-trip, checksum validity |
| `oras-checkpoint-main` | OR/AS identification and block-layout independence |
| `xy-edited-box-main` | One-slot edit; compare unchanged bytes and checksum regions |
| `oras-edited-party-main` | Party-only field and checksum preservation |
| `gen6-decrypted.pk6` / `gen6-encrypted.ek6` | Decrypt/encrypt and field-preservation round-trips |
| `gen6-form-cases.pk6` | Ordinary forms, temporary Mega forms, game-specific legality |
| `gen6-trade-cases.pk6` | Held-item trade evolutions and restricted trades |
| `bank-source.pk5` / `bank-expected.pk6` | Poké Transporter/Bank conversion golden pair |

**Assertions:** preserve all untouched save bytes except expected integrity fields; verify all checksums; round-trip both encrypted and decrypted Pokémon; reject unsupported forms or transfers instead of silently coercing; preserve trainer, encounter, ribbons, and handler history; test both XY and OR/AS independently. Obtain lawful, sanitized fixture saves; do not ship personal trainer identifiers.

## Bottom line

**Verified:** Dedicated XY/ORAS save classes, concrete XY constructor/block/offset APIs, `PK6` structure and decryption constructor, generic checksum helper, `main` support and Checkpoint compatibility statement, conversion subsystem presence.

**Not verified:** Checkpoint `main` exact sizes, Gen VI checksum calculation and repair path, OR/AS offsets, `.ek6` output method, detailed Mega/trade rules, and the PK5→PK6 transfer transformations. A pinned full-source checkout and direct tests are needed before treating those as implementation specifications.

**No implementation performed.**
