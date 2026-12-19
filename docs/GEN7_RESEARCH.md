# PKHeX.Core Generation VII (3DS) research

**Scope:** Sun, Moon, Ultra Sun, Ultra Moon only. **Excluded:** Let's Go (`SAV7b`, `PB7`). **Evidence level:** source-index inspection, not a pinned full checkout or runtime verification. **Verified** means directly observed source declaration; **Partial** means source location exists but call chain not inspected; **Unverified** means test requirement or hypothesis.

## Save adapters, Checkpoint `main`, editing

| Exact source path | Verified findings |
|---|---|
| `PKHeX.Core/Saves/SAV7.cs` | Common 3DS Gen VII save base exists; internal methods not traced. |
| `PKHeX.Core/Saves/SAV7SM.cs` | `SAV7SM : SAV7, ISaveBlock7SM`; `SAV7SM(Memory<byte> data)` passes `SaveBlockAccessor7SM.BlockMetadataOffset` to base, creates `new SaveBlockAccessor7SM(this)`, calls `Initialize()` and `ClearMemeCrypto()`; blank `SAV7SM()` uses `SaveUtil.SIZE_G7SM` and calls `ClearBoxes()`. |
| `PKHeX.Core/Saves/SAV7USUM.cs` | `SAV7USUM : SAV7, ISaveBlock7USUM`; byte-memory constructor initializes `SaveBlockAccessor7USUM` and calls `ClearMemeCrypto()`; blank constructor uses `SaveUtil.SIZE_G7USUM` and `boUU = SaveUtil.SIZE_G7USUM - 0x200`. |

Both game classes set `Party = Blocks.BlockInfo[04].Offset`, `Box = Blocks.BlockInfo[14].Offset`, `TeamSlots = Blocks.BoxLayout.TeamSlots`, then `ReloadBattleTeams()`. Both expose `Blocks`, `AllBlocks`, `Items`, `MysteryGift`, `PokeFinder`, `Festa`, `Daycare`, `Records`, `Played`, `MyStatus`, `Overworld`, `Situation`, `Config` and other block-backed properties. `SAV7SM.Personal => PersonalTable.SM`, `HeldItems => Legal.HeldItems_SM`; `SAV7USUM.Personal => PersonalTable.USUM`, `HeldItems => Legal.HeldItems_USUM`, with USUM-specific max IDs. **Do not interchange SM and USUM layouts.**

Sources: [SAV7SM.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV7SM.cs), [SAV7USUM.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/SAV7USUM.cs).

**Checkpoint:** PKHeX README explicitly supports save files called `main` and lists Checkpoint as a save-data manager. It expects data not encrypted with console-specific keys. **Unverified:** exact `main` lengths, recognition method, export method, secure-value handling. Inspect `PKHeX.Core/Saves/Util/SaveUtil.cs`, `SaveFinder.cs`, `SAV7.cs`, `SaveBlockAccessor7SM.cs`, and `SaveBlockAccessor7USUM.cs`. [README](https://github.com/kwsch/PKHeX).

## Checksums and preservation

- **Verified:** `SAV7SM` and `SAV7USUM` initialize with per-game `BlockMetadataOffset`, and expose `AllBlocks => Blocks.BlockInfo`. This establishes block metadata access, **not** the exact checksum algorithm.
- **Partial:** `PKHeX.Core/Saves/Util/Checksums.cs` has generic checksum helpers, but Gen VII checksum invocation, checksum-table positions and update method remain untraced.
- **Risks:** incorrect block checksum repair, altered metadata/footer, accidental overwrite of battle-team slot references, Festival Plaza, Pokédex, mystery gifts, or USUM-only state. Retain the original `main`, perform byte-diff round-trips and validate integrity independently.

## `.pk7` / `.ek7` serialization and editing APIs

**Verified:** `PKHeX.Core/PKM/PK7.cs` declares `PK7 : G6PKM` with interfaces including `IHyperTrain`, `IFormArgument`, `ITrainerMemories`, `IAffection`, `IPokerusStatus`, `IAppliedMarkings7`, ribbons and contest data. `PK7()` allocates `PokeCrypto.SIZE_6PARTY`; `PK7(Memory<byte> data)` calls private `DecryptParty`, which invokes `PokeCrypto.DecryptIfEncrypted67(data.Span)` and pads shorter inputs. `Clone()` duplicates data. Observed properties: `EncryptionConstant` offset `0x00`, `Sanity` `0x04`, `Checksum` `0x06`, `Species` `0x08`, `HeldItem` `0x0A`, `ID32`/`TID16` `0x0C`, `SID16` `0x0E`, `EXP` `0x10`. `PersonalInfo => PersonalTable.USUM.GetFormEntry(Species, Form)` is form-aware. [PK7.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/PKM/PK7.cs).

**Unverified:** exact `.pk7`/`.ek7` writer and re-encryption methods, stored-versus-party lengths, checksum recomputation, extension detection. Trace `G6PKM`, `PokeCrypto`, and `PKM`; do not assume `DecryptIfEncrypted67` proves input encryption or that file extension guarantees format.

## Forms, Zygarde, Totem, Alolan variants and trading

- **Verified data surface:** `PK7.PersonalInfo` uses `(Species, Form)` and `IFormArgument` is implemented. SM and USUM use distinct personal tables and held-item sets.
- **Unverified mechanics:** Zygarde cells/cores and 10%/50%/Complete behavior; Power Construct; Totem size/forms and availability; Alolan regional variants; special form legality; trade evolution, item consumption, event/legendary trade restrictions and cross-title compatibility. Exact rule methods were **not** established. Inspect `PKHeX.Core/Legality/`, `PKHeX.Core/PKM/Util/Conversion/FormConverter.cs`, and game-specific personal/encounter data. Do not equate a writable `Form` field with a legitimate permanent form or tradable entity.

## Migration: Gen VI → VII; Virtual Console Gen I–II → VII

- **Partial:** `PKHeX.Core/PKM/Util/Conversion/EntityConverter.cs`, `EntityConverterResult.cs`, `TransporterLogic.cs` are relevant conversion targets. Exact PK6→PK7 transformations, legality checks and Pokémon Bank metadata handling remain untraced. [Conversion directory](https://github.com/kwsch/PKHeX/tree/master/PKHeX.Core/PKM/Util/Conversion).
- **Verified historical source:** PKHeX collaborator identifies legal VC Gen I/II → Gen VII Pokémon Bank transfer support. A cited implementation in `PKHeX.Core/PKM/PK1.cs` has `public PK7 ConvertToPK7()` and assigns `EncryptionConstant`, species, EXP, nature via `Experience.GetNatureVC(EXP)`, moves, `Locations.Transfer1`, handler data, language and randomized IVs, with shiny and ability handling. This is a **historical example**, not proof the current master implementation is identical. [Maintainer discussion](https://github.com/kwsch/PKHeX/discussions/3551).
- **Unverified:** current `PK2.ConvertToPK7()` signature and Gen II-specific rules; exact eligibility filters, OT/name normalization, encounter metadata, gender, nature, hidden ability and transfer-date semantics. Test both generations independently; do not treat property-copy conversions as authentic Bank transfers.

## Proposed fixtures (not claimed to exist)

| Fixture | Validation |
|---|---|
| `sm-checkpoint-main` | SM recognition, unchanged round-trip, checksums |
| `usum-checkpoint-main` | USUM recognition and independent block metadata |
| `sm-box-edit-main`, `usum-party-edit-main` | Minimal changed bytes, party/box integrity, battle teams |
| `pk7-decrypted.pk7`, `pk7-encrypted.ek7` | Encrypted/decrypted round-trips and field preservation |
| `zygarde-forms.pk7`, `totem-forms.pk7`, `alolan-forms.pk7` | Form and title-specific legality |
| `trade-restrictions.pk7` | Item evolutions, prohibited/unsupported trades |
| `bank-source.pk6`, `bank-expected.pk7` | Gen VI → VII conversion golden pair |
| `vc-gen1-source.pk1`, `vc-gen2-source.pk2`, `vc-expected.pk7` | VC Bank transfer semantics, IVs, nature, abilities, OT/handler |

**Assertions:** preserve untouched bytes except expected checksum fields; verify all save blocks; preserve party-only fields; distinguish legal forms from battle-only states; retain ribbons/memories/handler history; reject unsupported migrations without silent coercion. Use sanitized lawful saves.

## Summary

**Verified:** SM/USUM separate save classes and constructors; block accessors, offsets via metadata, editing properties; PK7 constructor/decryption path and field offsets; Checkpoint `main` support statement; historical Gen I VC conversion example.

**Unverified:** exact Gen VII save sizes, checksum update routine, `.ek7` export, Zygarde/Totem/regional/trade rule methods, current PK6→PK7 and PK2→PK7 conversion logic. A pinned source checkout plus golden fixtures is necessary before treating these as implementation contracts.

**No implementation performed. Let's Go excluded.**
