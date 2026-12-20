# Generation support matrix

**Universal Transfer:** optional custom I–VII adapters have representative synthetic coverage for all 49 directed generation pairs and incoming/return samples in 28 game contexts. This does not qualify every species/form/item/language or every game-pair combination. Existing strict routes remain unchanged; Universal requires its own consent and preservation lineage. See [restrictions and manual qualification](UNIVERSAL_TRANSFER.md) and [the audited policy](UNIVERSAL_TRANSFER_PLAN.md).

**Link VC qualification:** the six installed English title IDs currently detected by the 3DS client use `sav.dat`: Red/Blue/Yellow expect 32768 bytes; Gold/Silver/Crystal expect **32784 bytes**, including an opaque 16-byte clock-related suffix. Desktop read, entity extraction, managed working-copy changes, archive reopen and exact original/working export preserve that suffix. Sender title/layout/size checks are applied before native import. Raw Gen II 32768-byte saves remain supported separately. This does not qualify arbitrary emulator footers, other regions or actual hardware behavior. See [automated results and hardware procedure](../clients/3ds/README.md#virtual-console-save-extraction).

**Phase 1 runtime evidence** — The international Red/Blue reader passed synthetic raw 32 KiB tests for trainer, party, active and inactive boxes, badges and dex. Export copies original bytes. See [Task 006.3](#task-0063--bank-transfers) for current transfer scope. One manual Red import and a separate real-save archive round trip passed below. Emulator-specific and cartridge compatibility remain unqualified. All following S marks describe upstream evidence only. S means a source path exists in the [pinned PKHeX.Core](REPOSITORY_AUDIT.md), including mutable PK fields and save serialization. It applies at family level only. The upstream matrix alone implies no runtime guarantee. Green is inferred from shared Japanese layout, with no dedicated Green detector established. T denotes a proposed policy gate, V a source check. Arrows indicate entity conversion candidates only. Sizes in KiB refer to raw payloads.

| Game | Save format | Read support | Write support | Pokémon extraction | Pokémon insertion | Trading | Conversion | Validation | Source library | Known limitations |
|---|---|---|---|---|---|---|---|---|---|---|
| Red | I · 32 | S | S | PK1 S | PK1 S | T1 | ↔ II | V1 | Core SAV1 | RB ambiguous |
| Blue | I · 32 | S | S | PK1 S | PK1 S | T1 | ↔ II | V1 | Core SAV1 | RB ambiguous, JP Blue distinct release |
| Yellow | I · 32 | S | S | PK1 S | PK1 S | T1 | ↔ II | V1 | Core SAV1 | Starter/friendship heuristic |
| Green | I · 32 | S | S | PK1 S | PK1 S | T1 | ↔ II | V1 | Core SAV1 | Japanese layout only, inferred |
| Gold | II · 32/64 | S | S | PK2 S | PK2 S | T2 | ↔ I only | V2 | Core SAV2 | GS ambiguous, Korean layout |
| Silver | II · 32/64 | S | S | PK2 S | PK2 S | T2 | ↔ I only | V2 | Core SAV2 | GS ambiguous, Korean layout |
| Crystal | II · 32/64 | S | S | PK2 S | PK2 S | T2 | ↔ I only | V2 | Core SAV2 | Separate JP/INT checks |
| Ruby | III · 128 | S | S | PK3 S | PK3 S | T3 | → IV | V3 | Core SAV3RS | RS family |
| Sapphire | III · 128 | S | S | PK3 S | PK3 S | T3 | → IV | V3 | Core SAV3RS | RS family |
| Emerald | III · 128 | S | S | PK3 S | PK3 S | T3 | → IV | V3 | Core SAV3E | Expanded flags |
| FireRed | III · 128 | S | S | PK3 S | PK3 S | T3 | → IV | V3 | Core SAV3FRLG | FRLG family |
| LeafGreen | III · 128 | S | S | PK3 S | PK3 S | T3 | → IV | V3 | Core SAV3FRLG | FRLG family |
| Diamond | IV · 512 | S | S | PK4 S | PK4 S | T4 | → V | V4 | Core SAV4DP | DP family |
| Pearl | IV · 512 | S | S | PK4 S | PK4 S | T4 | → V | V4 | Core SAV4DP | DP family |
| Platinum | IV · 512 | S | S | PK4 S | PK4 S | T4 | → V | V4 | Core SAV4Pt | Pt-specific blocks |
| HeartGold | IV · 512 | S | S | PK4 S | PK4 S | T4 | → V | V4 | Core SAV4HGSS | HGSS family |
| SoulSilver | IV · 512 | S | S | PK4 S | PK4 S | T4 | → V | V4 | Core SAV4HGSS | HGSS family |
| Black | V · 512 | S | S | PK5 S | PK5 S | T5 | No onward I–V | V5 | Core SAV5BW | BW family |
| White | V · 512 | S | S | PK5 S | PK5 S | T5 | No onward I–V | V5 | Core SAV5BW | BW family |
| Black 2 | V · 512 | S | S | PK5 S | PK5 S | T5 | No onward I–V | V5 | Core SAV5B2W2 | Sequel blocks |
| White 2 | V · 512 | S | S | PK5 S | PK5 S | T5 | No onward I–V | V5 | Core SAV5B2W2 | Sequel blocks |

## Format boundaries and validation

See [SaveUtil predicates and factory](https://github.com/kwsch/PKHeX/blob/95a9d43196354e62679eab04b0ae37ea67dfb9be/PKHeX.Core/Saves/Util/SaveUtil.cs#L236), Saves/SAV1.cs through SAV5.cs (ChecksumsValid and SetChecksums), and SaveFile slot APIs in the audit. Same-size collisions require structural recognition before validation.

- **V1** checks the RBY checksum over a defined main-data range. Inspect packed lists, active box, names and counts separately. SAV1 estimates Yellow from starter or Pikachu friendship. Manual title labels remain user assertions.
- **V2** uses layout-specific checksum information. GS and Crystal have international and Japanese predicates, GS also Korean. Both size candidates pass an initial filter. Do not infer locale solely from size. Check duplicate regions and egg markers.
- **V3** tests main sector presence and checksums. Verify active slot selection and preserve inactive sectors. A 64 KiB half-size constant exists but IsG3 requires 128 KiB. Reject half dumps pending a separate recovery study.
- **V4** uses family general footer offsets and magic, then general/storage and extra-block checks. Verify active copies independently, including Korean data.
- **V5** validates family-specific footer CRC and block checksums. 0x24000 and 0x26000 are internal lengths in recognition, insufficient as standalone raw inputs.
- For all, parse a copy, check party and box bounds and entity structure, then optionally run LegalityAnalysis. For edits serialize, reopen, verify checksums and exact intended changes, including side effects. Unknown differences block writes.

| Input | Audited behavior | Proposed handling |
|---|---|---|
| .sav, .srm, extensionless | Memory parser accepts recognized payloads. No universal extension contract. | Identify by content. Preserve original extension and bytes. |
| RTC trailer I–III | Saves/Util/Recognition/SaveHandlerFooterRTC.cs considers 7 bytes or even 12–48 after 32/64/128 KiB. Size heuristic only. | Demand valid inner layout. Require producer-specific fixtures before modified export. |
| DeSmuME .dsv IV–V | SaveHandlerDeSmuME.cs expects 524288 + 122 bytes and terminal marker <code>&#124;-DESMUME SAVE-&#124;</code>. SaveUtil retains split metadata. | Test both families and exact trailer retention. Reject mismatched marker or length. |
| Other padding, states, ROMs, hacked layouts | No safe general conversion established. | Reject with reason. Never trim by guess or force parser via manual title. |

## Gameplay constraints and proposed gates

These are research leads from [trade mechanics](https://bulbapedia.bulbagarden.net/wiki/Trade), separate from source evidence. Require tested rules for both games, language, unlocks, party viability, evolution, mail, held items and forms. Unknown rules block an official-mode operation. An archive placement must be labeled separately.

- **T1** Same-generation link trades within compatible encodings. Block Japanese/non-Japanese pairs. Test trade evolutions such as Kadabra. Preserve catch-rate bytes.
- **T2** GS/Crystal within compatible layouts. Western pairs are candidates. Quarantine Korean cross-language cases due to text loss even where linking works. Test eggs, item-triggered evolution and Everstone exceptions by generation.
- **T3** Hoenn and Kanto pairs require progress checks. FRLG inter-region exchange depends on Celio’s Network Machine. Check Emerald National Dex restrictions and egg eligibility per pair.
- **T4** Check DP/Pt/HGSS form differences, Griseous Orb removal and non-tradable Spiky-eared Pichu.
- **T5** Check BW versus sequels for unavailable forms and moves. Block fused Kyurem. Verify counterpart-specific evolutions such as Karrablast with Shelmet.

| Route | Required preflight and side effects |
|---|---|
| [Time Capsule](https://bulbapedia.bulbagarden.net/wiki/Time_Capsule) I ↔ II | Reciprocal trade. Check unlock and entire II party for eggs, post-I species and moves. Check mail, language, item/catch-rate mapping and loss of II-only data. Never silently delete a move. |
| II → III | No official direct path. Deny, including chained shortcuts. |
| [Pal Park](https://bulbapedia.bulbagarden.net/wiki/Pal_Park) III → IV | One-way groups of six, no eggs or prohibited HM moves. Check unlock, language match with Korean destination exception, outstanding captures and DPPt daily limit per source. HGSS differs. Require evidence for clock-dependent state. Preview name, item and met-data mapping. |
| [Poké Transfer](https://bulbapedia.bulbagarden.net/wiki/Pokeshifter) IV → V | One-way six selected, check unlock, matching language, eggs, source HM list and Spiky-eared Pichu. Return held items to source bag on successful transfer, validate space and record captured subset. |

PK3→PK4 and PK4→PK5 do not implement these complete game sessions. No reverse official route for either. Until all effects can be represented, keep official-mode commits disabled. Preserve immutable originals even when a working source loses a slot.

## Manual test · Pokémon Red

Recorded 2026-12-13. The user reported a successful manual test. A separate read-only check ran the Phase 1 adapter on both supplied files and compared the results with the raw save fields.

| Test detail | Result |
|---|---|
| Tested game | Pokémon Red according to the supplied filenames. The parser identified the shared international Red/Blue structure. |
| Emulator and core | Unverified. The files do not identify the emulator or confirm use of the Gambatte core. |
| Original save format | Raw Game Boy SRAM supplied as both `.sav` and `.srm`. The original extension is unconfirmed. |
| File size | 32,768 bytes (32 KiB) each. Both files passed the main checksum check. |
| Successful import | Passed according to the user's manual report. Both files also parsed successfully with the adapter. The extension used in the UI is unconfirmed. |
| Correctly extracted information | Trainer ID matched the raw field. Play time was 194:07:44, with 6 party Pokémon, 103 PC Pokémon, 8 badges, 149 species seen and 148 owned. These values matched independent checks of the save bytes. Trainer name and individual Pokémon details were not independently checked. |
| Successful archive reopening | Unverified for this manual test. No archive or explicit reopening result was supplied. |
| Successful original export | Unverified for this manual test. The two files matched byte for byte and by SHA-256, but neither was identified as a Dexarium export. |

The files represent one save under two extensions. They were read in place and were not added to the automated fixtures.

## Task 003 preservation qualification

2026-12-13 · macOS arm64 · one Pokémon Red playthrough supplied under two filenames. The following results supersede the open archive/export questions from the earlier manual test. They do not change upstream game support. The emulator, core, original suffix and production method remain unknown.

| Check | Result | Evidence |
|---|---|---|
| Original baseline and post-test comparison | Passed | Both originals and the export were 32,768 bytes and compared equal with cmp and SHA-256. |
| Import and duplicate detection | Passed | An empty archive was created first as required by the UI. The copied .sav was imported. The .srm triggered a duplicate notification. Explicit association retained one profile, the .sav basename and one .srm alias. |
| Full process restart and reopening | Passed | Packaged Dexarium ran in two separate processes (78232 then 78236). The first exited before the second opened the archive. The profile UUID persisted. |
| Trainer and Pokémon | Passed | Complete serialized analysis matched across processes, including trainer, 6 party and 103 PC records. Trainer ID matched raw bytes. Time 194:07:44, 8 badges, 149 seen and 148 owned. This tests consistency, not in-game accuracy of every nickname. |
| Original export and ZIP recovery | Passed | Export and independently extracted original matched the source. Inventory sizes, hashes, manifest comment, metadata and previous archives verified separately. |
| Duplicate order, skip, repeat and linking | Passed | Synthetic xUnit cases covered both extension orders, unchanged archive on skip, explicit linking and no repeated alias. |
| Missing member and absent inventory row | Passed | Rejected independently, including recomputed manifest digest. |
| Modified payload, manifest, JSON or SQLite | Passed | Synthetic corruptions rejected. |
| Truncated ZIP and broken save references | Passed | Truncation and a dangling UUID with recomputed hashes were rejected. Invalid alias paths were rejected. |
| Interrupted creation and update | Passed | Injected exceptions and separate worker exits at SQLite generation. No partial destination on create. Existing archive remained byte-identical and reopened with one profile after abrupt exit. |
| Existing archive protection | Passed | Valid and damaged targets resisted create-overwrite. Stale revisions and damaged archives were rejected. A pre-link recovery copy reopened with its original metadata. |
| Native picker, drag/drop and button interactions | Requires manual verification | Desktop smoke automation invoked the view model directly. See the [manual procedure](../README.md#manual-checks-still-required). |
| Gambatte game load | Not tested | RetroArch was installed, but no Gambatte core was found in its standard core folder and no matching ROM was supplied. |
| Original emulator game load | Requires manual verification | Provenance unknown. File equality does not verify Continue in the source emulator. |
| Power loss and hardware faults | Not tested | Forced process exit does not simulate storage failure. |

SHA-256 of both source files and the exported save

```text
a340b14845d3683391e6bbdf570d9ba2f8b2691adb5305836d762b0b2b42d769
```

SHA-256 of the serialized analyzer report, identical before and after restart

```text
ab47ff910aaa315d333a4f2f5742a4aa3d55df00caae99054b59a175a147f308
```

The dry run used private disposable copies. No personal save or archive was added to the automated test fixtures.

## Task 005 · storage capabilities

| Source | Entity capture | Independent recovery | Limit |
|---|---|---|---|
| International Red / Blue, raw 32 KiB, v2 import or v1 migration | Passed synthetic party, active box and initialized inactive box tests | Exact 67-byte party and 56-byte box components | Game remains ambiguous unless manually labeled. This is not a PK1 file export. |
| Existing v1 archive opened in place | No automatic capture | Original save export remains available | Explicit migration creates the collection graph. |
| Standalone opaque payloads, including synthetic future format | Domain ingestion and recovery passed | Raw bytes, format and optional attributes persist | No parser, game support, legality or insertion claim. |
| Other games | No new capture adapters | No new game qualification | Prior source audit only. |

No generation ceiling was added. No automatic trade, edit, conversion or transfer logic was enabled. The real-save evidence above belongs to Task 003. Task 005 used synthetic data only.

## Task 006 · runtime Bank qualification

| Source | Import into Bank | Export | Evidence and limits |
| --- | --- | --- | --- |
| International Red/Blue v2 observations | Select captured party and PC identities | Exact .bin or validated 69-byte .pk1 wrapper | Synthetic tests passed. No insertion into games. |
| International standalone .pk1 | Verified 69-byte layout only | Exact .pk1 | Synthetic round trip passed after reopening without saves. |
| Other standalone layouts, regions and generations | Unsupported | No wrapper qualification | A retained opaque payload gives no parsing guarantee. |

See [layout details and digests](POKEMON_IMPORT_EXPORT.md). No new emulator qualification.

## Task 006.3 · Bank transfers

International raw 32 KiB saves only. Synthetic tests cover 36 ordered pairs across six labels, including distinct saves of the same title. Shared Red/Blue and Gold/Silver layouts use manual labels. Yellow uses PKHeX detection. Real emulator play remains unverified for these transfers.

| From / to | Red, Blue, Yellow | Gold, Silver, Crystal |
| --- | --- | --- |
| Red, Blue, Yellow | Generation I storage | PKHeX PK1 → PK2 with catch-rate item mapping and initial friendship |
| Gold, Silver, Crystal | PKHeX PK2 → PK1 with species and move checks before conversion | Generation II storage |

The [Time Capsule restrictions](https://bulbapedia.bulbagarden.net/wiki/Time_Capsule) are applied to the selected Pokémon for offline conversion. A Generation I destination requires species 1–151 and moves through 165. Reject eggs, Mail and unsupported items. Do not compact a party containing linked Mail. Generation II friendship, Pokérus and met fields do not carry back into Generation I. Original representations remain archived. No full legality or link-trade simulation.

The adapter verifies both Generation II checksums, rejects mismatched active PC copies when writing that box, and exposes initialized Generation I storage only. Empty targets append in game order. Block full targets, unknown routes, unsupported regional layouts, RTC trailers, save states and Generation III+ on these Game Boy routes.


## Task 009 · GBA save management

The international Ruby/Sapphire, Emerald and FireRed/LeafGreen adapters support offline PK3 movement within Generation III. The Analyzer counts National registrations separately from party and PC ownership. The shared layouts require a user label for exact game identity. Synthetic verification covers rotated main sectors, inactive copy preservation and exported working data. Real emulator qualification is pending.

## Task 010 · Nintendo DS saves

Diamond/Pearl, Platinum and HeartGold/SoulSilver share National registration and Living Dex tracking through species 493. The Analyzer counts eight badges in Sinnoh and sixteen in Johto/Kanto. Paired games use a shared layout label until the user chooses a title.

Synthetic tests cover 512 KiB saves and DeSmuME wrappers, independently selected general and PC blocks, active CRC failures, sparse storage, Bank transfers, editor undo, legality, PK4 serialization and one-way PKHeX archive migration. Supplementary blocks, inactive copies and the 122-byte DeSmuME footer are retained. Real emulator validation is pending. Offline conversion does not certify official Pal Park eligibility. Reverse migration and incompatible forms are blocked.

## Task 011 · Unova

Black, White, Black 2 and White 2 support party and PC analysis, archived originals, working export, Bank moves, compatible same-generation transfers and one-way PKHeX conversion from Generation IV. Synthetic saves passed 512 KiB raw and DeSmuME wrapper tests. Targeted writes update the affected block CRC, its mirrored entry and the checksum table CRC. The backup, supplementary data and wrapper remain outside those writes. Game registration and collection ownership are independent. Real emulator loads and visual acceptance remain unverified.
