# Repository audit · Phase 0

**Recommendation for review.** Use PKHeX.Core behind one managed adapter, subject to the [license decision](LICENSING.md). Design storage, transactions and rules independently. No application support has been established. This is static inspection of Git checkouts, including test bodies and fixture filenames. No binaries were loaded, suites run or saves imported. No code was vendored.

## Reproducible evidence

Paths below are relative to these immutable source trees. To reproduce, check out each revision, verify HEAD and inspect the named symbols. PKSM requires its matching core gitlink.

| Tree | Revision |
|---|---|
| [PKHeX](https://github.com/kwsch/PKHeX/tree/95a9d43196354e62679eab04b0ae37ea67dfb9be) | 95a9d43196354e62679eab04b0ae37ea67dfb9be |
| [PKVault](https://github.com/Chnapy/PKVault/tree/a11c475487599cce1fce52a30f65f0b93702003d) | a11c475487599cce1fce52a30f65f0b93702003d |
| [PKSM](https://github.com/FlagBrew/PKSM/tree/9cad15694c1e90cc058ddd285eb68d56c7ad9ac8) | 9cad15694c1e90cc058ddd285eb68d56c7ad9ac8 |
| [PKSM-Core](https://github.com/FlagBrew/PKSM-Core/tree/d9bca6fcdf622760a0aa963565b102276e2ae2a3) | d9bca6fcdf622760a0aa963565b102276e2ae2a3 |

## PKHeX · reusable engine

Paths under PKHeX.Core. Its project targets net10.0 and declares no direct PackageReference there. Exclude sibling WinForms and Drawing projects.

1. [SaveUtil.cs](https://github.com/kwsch/PKHeX/blob/95a9d43196354e62679eab04b0ae37ea67dfb9be/PKHeX.Core/Saves/Util/SaveUtil.cs#L494) exposes TryGetSaveFile(Memory<byte>, out result, path). Inspect lines 236–413 for raw predicates, 597–648 for split metadata and constructor dispatch. The [matrix](GENERATION_SUPPORT_MATRIX.md) maps all 21 titles. Pass a private copy. Preserve the untouched input before any parse or serialization.
2. Saves/SaveFile.cs supplies GetPartySlotAtIndex, GetBoxSlotAtIndex and matching Set methods, EntityImportSettings, overwrite protection queries and Write(BinaryExportSetting). Setters can change related data. Check EntityWriteChanges, party counts, dex, active box and every unexpected byte difference. Even cloning SAV1 calls GetFinalData. Never use Write for original export.
3. Saves/SAV1.cs and SAV2.cs expose OT, TID16, Badges, GetSeen and GetCaught. Inspect Substructures/Gen12/SAV1Offsets.cs and SAV2Offsets.cs for layout differences. Record unavailable fields explicitly. Species access in PKM/PK1.cs and PK3.cs maps internal identifiers. PK1 through PK5 have mutable properties. Only expose individually tested edits. I–II need names and locale alongside record bytes.
4. [EntityConverter.cs](https://github.com/kwsch/PKHeX/blob/95a9d43196354e62679eab04b0ae37ea67dfb9be/PKHeX.Core/PKM/Util/Conversion/EntityConverter.cs) provides ConvertToType and EntityConverterResult. Inspect PK1→PK2, PK2→PK1, PK3→PK4 and PK4→PK5 methods. The early-generation PK7 path cannot bridge II to III. Disable incompatible reflection fallback, isolate static settings and preflight eggs. PK4 conversion can clear items and remove moves. Capture all differences before accepting a derived variant.
5. SaveFile.ChecksumsValid, PKM.Valid and LegalityAnalysis answer different questions. Report structural checks, entity plausibility and route eligibility separately. No reviewed API establishes authentic origin or an atomic two-save trade.

## PKVault · implement the workflows independently

PKVault.Core targets .NET 10 but references a local PKHeX.Core.dll, EF Core SQLite and design tooling, NSwag, multipart parsing, logging and filesystem abstractions. Backend, Desktop, Mobile and frontend are separate trees. Binary version equivalence with the audited Core is unverified.

| Evidence under PKVault.Core | Finding and design consequence |
|---|---|
| db/entity/PkmVariantEntity.cs and db/loader/PkmVariantLoader.cs | ID, hash, main/external flags, file FK, box/slot and attached-save IDs coexist with PKHeX EntityContext. Separate immutable variant identity from mutable location and preferred display choice. |
| storage/wrapper/SaveWrapper.cs and [MovePkmAction.cs](https://github.com/Chnapy/PKVault/blob/a11c475487599cce1fce52a30f65f0b93702003d/PKVault.Core/storage/data-action/MovePkmAction.cs) | Nullable source/target save IDs route bank and save moves through loaders and variant actions. Model each operation explicitly and check both snapshots at commit. |
| storage/services/PkmConvertService/PkmConvertService.cs, PK3Converter.cs | Backward dispatch includes PK3 to PK2 and PK5 to PK4. Treat these as custom transformations. Exclude them from official migration. |
| dex/services/gen/DexMainService.cs, Dex123Service.cs, Dex4Service.cs, Dex5Service.cs | Central species/form registration and generation-specific handlers suggest separate derived collection and save dex views. |
| backup/services/BackupService.cs | CreateBackup builds an in-memory ZIP. RestoreBackup accepts flags and a safety-backup option. Require verified backups and staged restore in our design. |

Selective reuse would require reconciling engine versions, settings, loaders, schema, file semantics and licensing. No stable independent exchange contract was established. Reconsider only for a separately specified, fixture-tested importer.

## PKSM · reference and differential test ideas

The 3ds client links citro2d/3d. common, tests and external sit alongside the C++ core. In core/source/sav, Sav.cpp selects formats, Sav1.cpp and Sav2.cpp implement party and box pkm overloads and finishEditing. SavRS/E/FRLG, SavDP/PT/HGSS and SavBW/B2W2 supplement numbered bases. Later families include XY/ORAS, SUMO/USUM, LGPE, SWSH and PLA. These later files were inventoried only.

Sav::transfer dispatches convertToG* methods. invalidTransferReason screens moves, species, form, ability, item and ball. The client’s 3ds/source/gui/screen/MiscEditScreen.cpp posts to a legality endpoint. Exclude that network path. 3ds/source/Bank.cpp tags generation and distinguishes Japanese and international PK1/PK2 lengths with names. titles/loader.cpp under the same root discovers Checkpoint and PKSM folders and backs up by title ID. Preserve that layout awareness without adopting device storage or adding a native interop dependency.

## Tests and fixture limits

- PKHeX Tests/PKHeX.Core.Tests/Legality/LegalityTests.cs distinguishes public and private corpora. Legal/Generation 2 under Legality contains PK2 samples. Saves/SafariZoneMap4Tests.cs and SAV5DLC.cs are narrower than title-wide round trips.
- PKVault.Core.Tests/assets contains PK1–3 examples and a French Sapphire .srm. Scripts/generate-convert-view/saves includes Crystal, Sapphire, FireRed and Diamond files. PkmConvertServiceTests exercises forward and backward cases. BackupServiceTests covers ZIP creation and full/partial restore. SaveWrapperTests and SavePkmLoaderTests are additional leads.
- PKSM tests/SaveRecognitionTests.cpp exercises DeSmuME, RTC, padding and rejection with constructed inputs. BankFileTests.cpp, SaveIndexTests.cpp and TransferProtocolTests.cpp are separate targets. Protocol coverage does not establish gameplay legality.

No complete, redistribution-cleared title × language × wrapper corpus was established. Keep these as references. Obtain dedicated, consented nonpersonal fixtures with recorded rights and expected outcomes per the [roadmap](DEVELOPMENT_ROADMAP.md).
