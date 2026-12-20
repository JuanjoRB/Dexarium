# Link return copies — safety milestone

> **Current UI/protocol:** Link **0.17.0** adds a saved-copy manager and a separate existing-save send workflow. The current behavior and retention policy are documented in “Link save manager” below; earlier milestone notes describe the original implementation. All live-write qualification gates remain closed.

## Current qualification

**Phase 1 implemented; Phase 2 Silver VC dry-run and candidate adapter implemented; hardware acceptance pending.** Production live writes remain locked. The candidate writer is exercised only against mock FS services; no production UI action can enable it. Cartridge/DS writers and secure-value changes remain absent. An SD staging or dry-run success is never a restoration success.

| Title type | Desktop/native automated coverage | Enabled behavior | Hardware write qualification |
|---|---|---|---|
| Installed X/Y, Omega Ruby/Alpha Sapphire | All four exact title formats and native encrypted return interoperability | Authenticated SD staging | None; restoration blocked |
| Installed Sun/Moon, Ultra Sun/Ultra Moon | Exact per-title format, size and native encrypted return interoperability | Authenticated SD staging | None; restoration blocked |
| English Red/Blue/Yellow VC | All three exact title IDs; complete 32768-byte `sav.dat` | Authenticated SD staging | None; restoration blocked |
| English Gold/Silver/Crystal VC | All three exact title IDs; complete 32784-byte `sav.dat`, including opaque clock suffix | Staging; Silver alone also has local restore/recovery dry-run | None; all live writes locked |
| CTR and DS cartridges | Existing upload regression coverage retained | Upload only; return requests blocked | No writer implemented |
| Other regions, injects, wrappers, titles or sizes | Not qualified | Return blocked | None |

The exact 14 layouts are shared in meaning by `Domain/LinkReturn.cs` and `clients/3ds/title_layout.h`, with cross-language tests checking their wire identifiers. Title/media/hash matching cannot prove a unique physical console: pairing authorizes the current connection; provenance remains sender-reported.

## Desktop and console workflow

1. Use a **disposable game save** and a disposable `.dexarium` collection. Upload it from the updated Link client and approve the import. Close the game before running Link.
2. Make a supported working-save change in Dexarium. **Export original** and **Export working** to new files for independent hash comparison. Do not overwrite either original.
3. Start a **new encrypted Link session** in Devices. Under **Return a working copy**, select the imported installed-title save and choose **Prepare return to 3DS**. Confirm after reviewing the staging-only explanation. The approved payload is a snapshot; later desktop edits require a new session.
4. Pair Link again using the existing QR or manual flow. Select the exact same game under Games, open **Transfer**, press **X** to select **Receive SD copy**, then **A** to review. **B** cancels before any request. Press **A** again to approve SD staging. Normal input is locked during processing; HOME interruption still invalidates the connection.
5. Expect green **Copies staged on SD** on 3DS and **Copies verified on SD** on Desktop. Both explicitly say the live game is unchanged. Do not start a game expecting the desktop edit to appear: live restoration is disabled.
6. Copy the three new files from SD to a separate backup location. Keep them all:
   - `sdmc:/3ds/DexariumLink/recovery/<transaction>.original.bin`
   - `sdmc:/3ds/DexariumLink/staged/<transaction>.working.bin`
   - `sdmc:/3ds/DexariumLink/transactions/<transaction>.dxr`
7. On the desktop, run `shasum -a 256` on the exported original, exported working file and corresponding SD copies. Expect original = recovery and working export = staged. For Gen II VC expect **32784 bytes** for every copy. Re-upload the console save into a fresh session without playing: expect its hash to remain the original hash.

Additional checks on disposable saves only:

- Cancel the first console review with **B**: no return request or new SD copies should appear.
- Queue one title and select another: expect a red mismatch error and no staged transaction.
- After importing a disposable save, change it by saving in game, close the game and attempt the queued return in a fresh session: expect changed-since-import rejection. Re-import before trying again.
- Disconnect Wi-Fi during reception: expect an error; the game stays unchanged. If the final receipt alone fails, expect an explicit warning and retained, verified SD files.
- Press HOME during reception, close Link and relaunch: expect responsive termination/restart, fresh pairing and retained existing recovery files. Do not remove the SD card during a write.

Return hardware evidence: title, installed/VC type, `.3dsx` or CIA launch, exact status/error, lengths and SHA-256 pairs, plus whether re-upload still matches the original. Do not send pairing secrets or personal save binaries.

## Verification and recovery rules

Desktop preparation requires an active registered save with working changes, a single unambiguous native installed-title provenance identity, a matching imported hash, correct complete file size and adapter-validated original/working formats and game labels. Archives, originals and working bytes are not mutated by preparation, queuing or reception. The existing archive schema and export workflow are unchanged.

The console hashes its complete current save before requesting a return. Desktop refuses a different title, media, format, length or baseline hash. The console authenticates the reply, checks the header, length and whole working hash, then **reads the live save again** to detect changes during transfer. There is no filename supplied by the network; SD paths use a fixed directory and a random hexadecimal transaction ID.

Staging conservatively requires free space for two full files plus 8192 bytes. It creates the recovery file first, flushes/closes it, then independently reopens and hashes it. It does the same for the working copy, then persists and verifies the transaction header. An identical retry reuses an existing file only after complete length/hash verification and a successful new flush and read-back check. An existing damaged or partial file is never overwritten or silently repaired. No recovery file is automatically deleted. Two files on one SD card are independent copies, **not** protection against losing or damaging that card: copy recovery files elsewhere.

If Wi-Fi disconnects before the response is complete, no files are staged. If acknowledgement fails after staging, the files remain and the 3DS explicitly reports that Desktop acknowledgement failed. If SD flush, read-back, capacity or any check fails, success is withheld and all existing recovery/partial files remain. A new pairing session gets a new transaction directory identity; preserve older files for inspection. No claim of power-loss atomicity or hardware-tested recovery is made.

## Implementation entry points

- `src/Dexarium.Domain/LinkReturn.cs`, `src/Dexarium.Application/LinkReturn.cs`: exact layouts and read-only validated snapshot preparation.
- `src/Dexarium.Link/Return.cs`, `Native.cs`: bounded authenticated return/receipt routes; existing uploads remain separate.
- `src/Dexarium.App/Devices.cs`, `src/Dexarium.Presentation/Presentation.cs`: explicit desktop preparation and status.
- `clients/3ds/network.c`, `return_copy.c/.h`, `main.c`, `ui_gpu.c/.h`: streamed response handling, validation, SD recovery/staging, console confirmation and results.
- `clients/3ds/tests/return/`, existing send harness/vector, `LinkReturn*Tests.cs`: host, cross-language and application guard regressions. Makefile tracks the new modules and test targets.

## Authenticated protocol extension

Existing discovery, pairing and upload frames are unchanged. New endpoints require the same paired peer, secret, challenge binding and five-minute session. Desktop queues only one explicitly approved immutable snapshot; uploads cannot replace a queued return. HTTP responses have exact bounded Content-Length and the client streams binary data separately from the bounded header buffer.

Every frame uses the existing ChaCha20-Poly1305 library integration with its existing role-derived keys and pairing challenge as associated data. New roles are separate from uploads:

| Endpoint | Request | Reply |
|---|---|---|
| `POST /link/return` | Role 5: nonce 12, encrypted request 54, tag 16 | Role 6: nonce 12, encrypted header 106 + entire save, tag 16 |
| `POST /link/staged` | Role 7: nonce 12, encrypted receipt 80, tag 16 | Role 8: empty-message authentication tag 16 under request nonce |

Request plaintext: title ID (16 ASCII hex), media (1, installed = 0), exact format code (1), save length (4 little endian), live baseline SHA-256 (32). Reply header: `DXR1` (4), transaction ID (16), title (16), media (1), format (1), length (4), baseline SHA-256 (32), working SHA-256 (32). Receipt: transaction ID (16), independently verified staged hash (32), independently verified recovery hash (32). The `.dxr` file is that 106-byte header; it is a staging record, not a signed hardware-restoration certificate.

Retrying the identical return request returns the same authenticated payload/transaction. A different request cannot replace a delivery within the session. Duplicate verified receipts are idempotent. Failed or expired pairing never authorizes a return. Staging is acknowledged only after both local copies have passed file read-back verification; Desktop relies on its paired client's report and does not independently inspect the SD card.

## Automated evidence

- **Passed:** 86 affected Link integration tests, including 14 native C/.NET return interoperability cases, six VC upload round trips, wrong title/media/format/length, changed-since-import baseline, malformed/authentication failures, duplicate request/receipt, original/working-byte preservation and existing pairing/upload regressions.
- **Passed:** six additional preparation guard cases cover absent working copy, absent/ambiguous provenance, cartridge source, damaged original and damaged working copy. Total affected .NET results: **92 passed, 0 failed, 0 skipped**.
- **Passed:** `make test-return` covers 14 installed layouts, all VC suffix lengths, header/hash rejection, insufficient SD space, interrupted SD writes/flush, corrupt existing files, verified retries and retained recovery files.
- **Passed:** `make test-send` covers existing six-title VC uploads plus fragmented 524422-byte response handling, wrong length, truncation, disconnect and interruption.
- **Passed:** `make test-return-network` executes the actual native `receiveReturn` flow using host platform mocks and real filesystem/crypto libraries: staging plus recovery, bad tag, incomplete reply, failed Desktop receipt, changed live save, short read and wrong format.
- **Passed:** desktop Apple Silicon bundle and both `.3dsx`/CIA compilation and packaging. Existing quirc warnings remain. No new library dependency.
- **Requires hardware/manual verification:** SD persistence/flush behavior, free-space reporting, HOME interruption during receive/staging, typography/colors and success/error screens, actual launch formats and all game interactions. No screenshots or hardware results fabricated.
- **Phase 1 historical evidence:** the .NET results above are from that milestone, not rerun during the native-only Phase 2 work. See the Phase 2 evidence below. No title is hardware-certified for restoration.

Focused commands: `make -C clients/3ds test-return test-return-network test-send build/vector`, then set `DEXARIUM_VECTOR` to the resulting absolute `build/vector` path for the affected `LinkReturn`, `NativeLinkTests`, `LinkTests` and `VirtualConsoleLinkTests` tests. Personal saves are excluded from fixtures.

## Phase 2/3 boundary and source inspection

Reviewed the installed libctru `services/fs.h` and Checkpoint's [restore flow in io.cpp](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/io.cpp), with [libctru declarations](https://github.com/devkitPro/libctru/blob/master/libctru/include/3ds/services/fs.h) as reference. These moving upstream references establish API locations, not a pinned or qualified Dexarium writer.

Checkpoint distinguishes CTR filesystem restore/commit/secure-value handling from DS SPI capacity/page-size detection and page writes. Its filesystem branch checks commit errors; it must not be copied as an atomic-write guarantee. The installed headers expose archive commit and secure-save APIs, but declarations and existing read access do not verify their safe use for each Dexarium target. No upstream restore code was copied in this milestone.

**Phase 2 stays blocked** until disposable-hardware testing qualifies per-title archive selection, exact `main`/`sav.dat` writes, flush/commit, secure-value policy, re-opened full-file read-back and recovery after injected commit/read-back failure. The recovery backup and current live fingerprint must be reverified immediately before an additional explicit on-console destructive confirmation. Preserve all unrelated files and Gen II's 16-byte suffix. Do not claim journal atomicity or automatic rollback without testing.

**Phase 3 stays separate and blocked:** qualify CTR cartridge archive writes independently of installed saves. For each DS chip, establish detected capacity, page size, write-enable/protection/status behavior and identity checks against pinned Checkpoint/libctru references before implementing any writer. Current DS code only reads; its read command and fixed read size do not authorize guessed erase/write offsets. Cartridge returns are unavailable in both desktop preparation and native staging.


## Phase 2 — Silver VC candidate adapter and dry-run

### Scope and safety gate

Only logical installed media `0`, title **0004000000172700**, `/sav.dat`, format code **13**, and **32784 bytes** qualify for the Silver adapter. Every byte, including the 16-byte clock suffix, is copied and compared. Gold, Crystal, Red/Blue/Yellow, other installed 3DS titles, other IDs, filenames/sizes, CTR cartridges and DS cartridges are blocked from this adapter. Their existing upload/staging support is unchanged except the bounded staging admission limit below.

**Production `silverLiveEnabled()` returns false.** The UI offers a two-step **dry-run** review, not an enabled restore button. Explicitly requesting a non-dry-run still returns `RestoreLocked` before any write access. The mock-only `DEXARIUM_RESTORE_HOST_TEST` gate is rejected by a compile-time error when `__3DS__` is defined. There is no UI, pairing command, runtime setting or Make option enabling hardware writes.

Your requested gate remains: **do not enable live writes until the title-specific adapter is reviewed and you have an independent disposable hardware save.** No hardware success is claimed. Commit semantics, secure-value policy and game acceptance for this Silver title still require review/physical qualification. The candidate deliberately does not delete secure values or guess other files/offsets. Checkpoint's generic secure-value reset is not assumed to be correct or unnecessary for Silver.

### Exact code paths

| Path | Responsibility |
|---|---|
| `clients/3ds/main.c`: `reviewRestore`, local restore input branch | Transfer → Y opens local staged-copy review; Up/Down selects a transaction; X shows optional technical details; Y switches working/recovery review; B cancels. A reviews, A again runs the dry-run while the production gate is closed. HOME return clears confirmation and rereads checks. |
| `clients/3ds/ui_gpu.c`: `browserRestore` | Exact selected game, Ready/Needs attention/Restoring/Verified/Recovery needed labels, blue/amber/green/red status, recovery information, expandable technical errors and explicit confirmation text. Live-confirmation styling exists behind the closed gate; it is not an available hardware action. |
| `clients/3ds/restore.c`: `restoreList`, `restoreInspect` | Bounded explicit transaction selection; exact record/ID/title/media/format/length; full recovery and working file sizes/hashes; current live baseline; append-only history inspection. Missing/corrupt files never trigger a guessed replacement. |
| `clients/3ds/restore.c`: `restoreRun` | Reloads and revalidates files and current save after review; requires confirmation; checks the production lock; persists an attempt record before calling the internal adapter; records the outcome without deleting previous records. |
| `clients/3ds/silver_restore.c`: `silverLayout`, `silverRead`, `silverWrite` | Silver-specific independent read/write adapter; production lock enforced again at the adapter boundary. Does not call or change `save_read.c`. |
| `clients/3ds/return_copy.c`: `returnCapacity`; `network.c`: `receiveReturn` admission | Bounds new staging files before requesting a payload; no protocol/frame/key changes and no automatic restore on receipt. |
| `clients/3ds/tests/restore/` | Mock filesystem service calls, fault injection, production-lock tests and real temporary SD-file inspection. All binary data is synthetic. |

The candidate write sequence uses installed libctru declarations: open `ARCHIVE_USER_SAVEDATA` with the exact SD/title binary path; open **existing** `/sav.dat` with READ|WRITE only; verify exact size and current SHA-256 **on that handle**; write bounded chunks and check every returned byte count; flush; check file close; commit the save archive; check archive close; reopen the archive and file and compare **all 32784 bytes**; check both closes. No CREATE, SetSize, truncation, delete, formatting, SPI commands or unrelated archive files. `restoreRun` supplies a freshly verified staged memory snapshot, not incoming network data.

This original adapter was checked against the [libctru FS API](https://github.com/devkitPro/libctru/blob/master/libctru/include/3ds/services/fs.h), particularly `FSFILE_Write`, `FSFILE_Flush`, `FSFILE_Close` and `FSUSER_ControlArchive`, and [Checkpoint's separate commit/error handling](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/io.cpp). Existing upstream references are moving branches; no hardware qualification or code reuse is inferred from them. No new Checkpoint code/assets were copied.

### Failure, recovery and retention

A normal restore requires the current save to match the imported baseline. A mismatch explains that newer game progress could be overwritten and blocks normal restoration. A second baseline check on the candidate write handle closes the preflight/open gap.

Any attempted write is considered potentially modifying, even when its service call fails. Short writes, interruption, failed flush/close/commit or incomplete/mismatched reopened read-back produce **Recovery needed**, never success or a claimed atomic rollback. Recovery is a **separate selected mode**, requires a verified original file and a fresh review of the current save, and would require separate confirmation after unlock. It can review a valid recovery backup even if the working copy is missing/corrupt. If live progress changes after recovery review, confirmation is invalidated. An already matching recovery copy does not trigger another write. Neither original files nor `.dxr` records are overwritten.

`transactions/<id>.restore.log` contains bounded append-only 72-byte `DXJ2` audit records: mode, phase, header hash and observed live hash. An incomplete/uncertain attempt blocks normal retry and directs the user to recovery review. A corrupt/partial log is retained and blocks automatic action; it is not silently repaired. The log reserves space for both attempt and outcome and stops at 16 records (at most eight complete attempts). A failed final audit write withholds verified success even if the data comparison passed.

New staging is limited to **eight retained entries per recovery/staged/transaction directory**, including partial or unknown entries; audit log files do not consume transaction slots. Scans are bounded to 128 directory entries. At the limit, further staging stops with a clear message instead of generating endless duplicates. Existing identical-frame retries remain idempotent within their accepted operation. This is an admission policy, **not automatic deletion or deduplication**. No recovery or transaction file is deleted by the app.

To free slots, copy older **complete matching transaction sets** (original, working, `.dxr`, and any `.restore.log`) to independent computer storage, verify their lengths/hashes, then move those older sets off SD yourself. Keep at least one independently verified recovery set on SD and its independent external copy. Do not discard partial/uncertain files until reviewed. Do not move the selected set while Link is running. Both copies on one SD card still do not protect against loss of that card.

### Automated evidence for this milestone

- **Passed:** `make test-restore`: **39 mock-write cases + 21 production-lock cases**. Covers wrong title/media/filename/length, wrong/renamed records, bad/missing/truncated recovery/working files, clock suffix, changed baseline, revalidation, consent/cancellation, exact writes, short writes, interrupted writes, failed flush/close/commit, failed/rejected read-back, retries, separate confirmed recovery, crash markers, audit limits, transaction selection and non-deleting retention. Production-lock cases cannot perform live writes.
- **Passed:** affected `test-return`, `test-return-network`, `test-send`, `test-saves` regressions. Includes 14 staging layouts, encrypted return plus verified SD backup, truncation/disconnect/interruption, six VC upload envelopes and **48** original read-only extraction cases.
- **Build:** `.3dsx` and CIA compiled/packaged with the production lock. Existing quirc warnings only. No new dependency or proprietary asset.
- **Not rerun:** desktop/.NET tests or full application suite; desktop protocol, archive schemas and working-save writing logic were not modified in this native-only milestone. Prior results above remain historical evidence.
- **Unverified:** console filesystem/commit behavior, game boot acceptance, secure-value requirements, persistence across power loss, physical SD/HOME interruption, UI rendering/input and real recovery. Mock success is not hardware success or proof of atomicity.

### Hardware acceptance — current dry-run build

1. Use a disposable installed **Pokemon Silver VC**, exact title ID above. Close the game. Retain a known-good original **outside the console's SD card** and verify its SHA-256 and 32784-byte length. Keep all original archive and recovery files. Do not use the only copy of a personal playthrough.
2. Install/launch the newly built `.3dsx` or CIA. In a disposable desktop archive, import from Link, make a supported working change and stage it using the unchanged authenticated Phase 1 workflow. Copy the complete staged set to independent storage and verify both hashes.
3. On Link select Silver → **Transfer → Y Restore review**. Select the intended transaction with Up/Down. Expect **Ready · dry run** and **live writes disabled**. X exposes title ID, `/sav.dat`, length and diagnostic details.
4. Press A once: expect explicit review describing replacement/recovery and that this build is a dry-run. B must cancel. Re-enter, A twice: expect **Dry run passed; no live progress replaced**. There must be no restore audit/write attempt and no live save change.
5. Re-upload the console save in a new session. Expect its full hash to remain the original baseline. Verify independent original/working/recovery files remain intact. Select another title: expect **Needs attention**, with no attempt to write.
6. For a disposable save only, save new in-game progress after import, close the game and repeat review: expect **Needs attention** explaining newer progress, never restoration. Import its current save to continue. Y recovery review must be separate and still locked; never automatically applied.
7. Test HOME → resume/close/relaunch during review. Expect confirmation cleared, fresh checks, responsive closure and all files retained. Report any display/cancel/technical-detail issue; no automated screenshot campaign was run.

Return: launch format, exact title, selected transaction prefix, Ready/error text, original and re-uploaded byte counts/SHA-256, and confirmation that the disposable save has an independently verified external recovery copy. Omit pairing secrets and personal binaries.

**Before live hardware testing:** review `silver_restore.c` and `restoreRun`, resolve Silver's secure-value/archive policy and confirm the independent disposable backup. A subsequent explicit change may unlock the adapter and its red live-replacement confirmation. Then test normal restore → full read-back → game boots with intended change → separately confirmed recovery → original hash/game loads. Commit-failure, interrupted-write and power-loss behavior remain unqualified until deliberately tested with disposable hardware data and a recovery method; do not induce these failures on valuable saves. No automatic rollback or recovery guarantee is offered.

## Generation II VC import diagnostics

A complete 32784-byte Silver transfer followed by `InvalidDataException in PkhexEngine.ReadSecond` establishes that parsing reached the Generation II reader; it does **not** identify a failed individual check. At the initial diagnostic milestone only the generic exception was available. The supplied-file follow-up below now identifies the secondary checksum failure; the generic exception alone did not establish it.

`ReadSecond()` now reports the first failing existing check in its original order, without changing acceptance rules. `GameBoy.Read()` reports its subsequent list checks separately. `Server.Reason()` accepts only the typed, defined code whitelist and fixed explanations. It does not echo diagnostic data, trainer/Pokémon names, species values, moves, strings or binary contents.

| Code | Exact existing rejection condition | Method |
|---|---|---|
| `G2_CHECKSUM` | `!save.ChecksumsValid` | `PkhexEngine.ReadSecond` |
| `G2_CURRENT_BOX` | `save.CurrentBox >= save.BoxCount` | Same |
| `G2_PARTY_COUNT` | `save.PartyCount < 1 || save.PartyCount > 6` | Same |
| `G2_TRAINER_MISSING` | `string.IsNullOrWhiteSpace(save.OT)` | Same |
| `G2_PLAYTIME_MINUTES` | `save.PlayedMinutes > 59` | Same |
| `G2_PLAYTIME_SECONDS` | `save.PlayedSeconds > 59` | Same |
| `G2_OCCUPIED_SPECIES` | Occupied `p.Species` is zero or exceeds 251 | `ReadSecond.Add` |
| `G2_OCCUPIED_VALIDITY` | Occupied `!p.Valid` after the species check | Same |
| `G2_LIST_COUNT` | `count > list.Capacity` | `GameBoy.Read` |
| `G2_LIST_TERMINATOR` | Nonblank list lacks `255` at `Offset + 1 + count` | Same |
| `G2_LIST_OCCUPANCY` | Extracted occupied count differs from stored list count | Same |
| `G2_SLOT_IDENTITY` | Non-egg list species disagrees with record species, record species outside 1–251, or extracted slot identity differs | Same |

**Confirmed correction:** diagnostic masking, not a demonstrated faulty save validator. `Analyze()` and `Upload.Validate()` were inspected and left unchanged in this pass. No checksum/structure guard was relaxed, no received data was resealed or normalized, no suffix was removed, and no save-writing or 3DS code was changed. Only synthetic regression fixtures recompute checksums to isolate an individual non-checksum failure.

**Passed:** 43 focused cases across targeted runs: 11 rejection fixtures exercised through the authenticated Silver upload endpoint; valid Gold/Silver and Crystal clock/last-box boundaries; valid empty PC lists retaining unused binary contents; all 12 fixed diagnostic renderings plus untrusted/unknown-code privacy tests; six native VC import/reopen/export round trips and six size rejections; four existing Gen II reader/checksum/egg regressions. Rejected source arrays remain byte-identical, including the suffix; rejected uploads create no pending offer. `G2_OCCUPIED_VALIDITY` has whitelist/rendering coverage; an independent valid-species PK2 fixture failing `p.Valid` was not reproduced. Apple Silicon desktop bundle rebuilt successfully. No full suite or 3DS rebuild was needed.

For a diagnostic retry, fully quit the old Desktop instance and launch the updated `artifacts/Dexarium.app`. Close the game on 3DS, start a fresh encrypted Devices session and upload Silver once. Use **Copy receiver log** and return the `code=G2_...` line and its fixed explanation; do not send trainer details or raw save contents. The updated receiver will identify the first failed condition rather than guessing from the original generic log.

If the code identifies a genuinely inconsistent save, keep the **entire 32784-byte file** and all independent backups. Obtain another read-only export with the game closed and compare full-file hashes against a known-good backup. Do not "fix" the checksum, trim the clock suffix or restore over live progress to get past validation. A proven valid-save false rejection should receive a narrowly scoped validator correction only after the failing condition is established.


### Supplied Silver file — read-only follow-up

The subsequently supplied local `sav.dat` is **32784 bytes**. It was inspected outside public fixtures using the installed **PKHeX.Core 26.12.2**. Its SHA-256 was checked before/after inspection and remained identical. The file is already Git-ignored; no private binary, trainer name, Pokemon data or clock bytes were copied into tests or documentation.

Confirmed results:

- Primary GS checksum over `0x2009..0x2D68`, stored at `0x2D69`: **valid**. The independently calculated sum matches the installed private `SAV2.GetChecksum()` result.
- PKHeX `SAV2.ChecksumInfo`: **Checksum 1 Valid, Checksum 2 Invalid.** The stored secondary checksum at `0x7E6D` does not match the primary checksum. A separate diagnostic sum of the documented discontinuous GS backup regions also does **not** match that backup's stored checksum; this is not merely a valid older backup with a different checksum.
- Current box, party count, trainer-name presence, minute/second ranges, occupied species/PKHeX validity, and raw party/PC count/terminator/identity checks all passed separate read-only inspection. These checks were inspected manually through SDK getters; the normal import path still stops at its checksum rejection.
- Parsing the complete file and a temporary in-memory 32768-byte diagnostic view gives the same checksum outcome. The clock suffix is **not the cause**. No shortened file was written and no suffix was removed from the original.

The rejection path is `PkhexEngine.ReadSecond()` → `!save.ChecksumsValid` → `G2_CHECKSUM`. PKHeX's aggregate checksum result rejects the inconsistent secondary checksum even though the primary data passes its checksum. This establishes inconsistent backup redundancy, not damage to every part of the playthrough. It does not establish when/how the secondary area became inconsistent or prove physical game acceptance.

No validation or writing policy was changed. Accepting this inconsistent file or rewriting its secondary checksum would require a separately reviewed policy/recovery change; this investigation does neither. Preserve the complete file and existing known-good backups. Compare another read-only export taken with the game closed against those backups before considering recovery. Do not restore from the failing secondary data or overwrite the only original. The [game's primary-first load routine](https://github.com/pret/pokegold/blob/master/engine/menus/save.asm) can refresh backup data during loading; opening the game is therefore not a read-only forensic operation. Make independent copies before any later game-managed recovery test.

**Passed:** two new synthetic regressions (32768-byte and 32784-byte variants) reproduce **valid primary / invalid secondary** and verify that both the engine and adapter still reject without changing any source bytes. They contain no personal save content. Earlier passing diagnostics were not rerun; no native or desktop build was necessary because production code did not change in this follow-up.


## Link save manager — 0.17.0

### Implemented milestones and entry points

| Milestone | Implementation | Automated evidence |
|---|---|---|
| 1. Transfer screen | `main.c`, `ui_gpu.c`, `ui_state.h`: large Send/Receive cards, original pixel arrows, explicit selected label and contrasting border, D-pad/touch/A review, X shortcut retained | Button/tab selection checks and ARM syntax checks; physical rendering still manual |
| 2. Saved copies | New `copy_catalog.c/.h`, `copy_ui.h`; fourth **Copies** tab and Y shortcut; records grouped by destination game; trainer/date/source when recorded; details, recovery review and recorded restore status | Synthetic listing, multiple copies per title, old/missing metadata and UTC/local date tests |
| 3. Existing sources | `Domain/LinkReturn.cs`, `Application/LinkReturn.cs`, Presentation and `App/Devices.cs`; always discoverable Send section, source/workflow/destination choices and availability reasons | Existing-source preparation and all 14 native C/.NET extended receive layouts |
| 4. Receive-or-keep | `network.c`, `Native.cs`, `Return.cs`, receive-success screen; verified reception followed by **Keep for later** or **View saved copies**; restore visibly disabled | Actual native receive flow with mock services, real temporary files and crypto; corrupt/incomplete reply, changed console state and failed acknowledgement checks |
| 5. Retention/cleanup | Content-addressed payload/recovery storage, protected named copies, explicit rename/delete, reference checks, immutable records and deletion markers | Repeated/deduplicated receives, separate recovery files, consent, missing backup, stale record, shared references, metadata corruption, insufficient space and interrupted-history checks |

No camera, game-detection, upload reader, Pokémon editing, `.dexarium` schema or game-write algorithm was redesigned. Original bytes and the complete Gen II clock suffix remain protected. The Silver read-only preview can read new content-addressed files; both application and native live-write gates remain false. **No title is hardware-qualified for restoration.**

### Current desktop workflow

Devices remains available only with a loaded collection. **Send** and **Receive** have separate tabs below the shared connection controls. Pending import reviews appear at the top of the shared area, visible from either tab. Switching tabs keeps the current session and pairing active; the selected tab is retained while navigating within the application. Start an encrypted **Link session**, then choose:

- **Return to original game:** existing strict `PrepareLinkReturn()` behavior. Working changes and a single matching installed-title Link receipt are required; the console must still match the imported original.
- **Send existing save to 3DS:** new `PrepareLinkSend()` accepts original or working bytes from a registered save without Link history. Select an explicit supported destination. Adapter validation, exact full length/format and known game-label matching are enforced; there is no conversion or padding. Unlabelled shared formats require an explicit destination choice and do not establish historical origin. Two reviews explain that earlier console progress is unknown, a current-console recovery copy will be taken, and reception does not restore the game.

Unavailable actions stay discoverable with a reason. Technical diagnostics are expandable. A failed validation does not queue a copy, modify source files or publish an archive change. The prepared outgoing copy is an immutable snapshot; editing afterward requires preparing a new session.

### Current 3DS workflow

Games, Connect, Transfer and Copies use L/R navigation. On **Transfer**, Left/Right or touch selects the large **Send save** / **Receive save** card, and A reviews before a second A starts. X remains a shortcut. Send continues to upload a read-only copy using the existing protocol.

After receiving, the success screen explicitly says the live game is unchanged. **Restore unavailable** is disabled; Up/Down selects **Keep for later** or **View saved copies**. A kept copy can be named or renamed in Copies. B closes the success screen while the stored copy remains safe. A failed acknowledgement can leave verified files on SD: browse Copies and inspect them before retrying; no live restoration occurred.

Copies groups records by destination game, then transfer time. Up/Down selects a copy, A opens actions, X shows details, and B returns. Named retention is user-confirmed. Delete opens a separate, fixed-selection confirmation; changing selection or HOME return cannot carry that consent forward. Recovery backups can be inspected separately; Silver’s existing recovery preview remains a read-only operation. If a screen cannot render, destructive actions are blocked rather than operating behind the fallback message.

Supported receive targets remain the **14 exact installed layouts** above: X/Y, Omega Ruby/Alpha Sapphire, Sun/Moon, Ultra Sun/Ultra Moon and the six registered GB/GBC VC titles. Existing supported cartridge uploads remain available. Cartridge reception/writes, DS writes, other IDs/layouts, missing VC suffixes and unsupported conversions are blocked. Inconsistent source checksums (including the supplied Silver backup-checksum case) remain rejected; this UI does not repair them.

### Protocol extension and recorded metadata

Existing discovery, rotating manual pairing, QR pairing, upload, `/link/return` and `/link/staged` remain supported. New clients use authenticated **`POST /link/receive`** with the same 82-byte role-5 request. Replies use role 6 with the existing nonce/tag/challenge binding and a **224-byte header** plus complete save; total overhead is **252 bytes**. No encryption primitive or pairing key derivation changed.

The first 106 header bytes retain the existing `DXR1` record. At offset 106: Unix UTC transfer timestamp (8 little-endian bytes); original-comparison-known flag at 114; UTF-8 trainer length at 115; up to 64 trainer bytes at 116; source enum at 180 (`1 = Dexarium Desktop`); remaining bytes reserved zero. Unknown fields are rejected, not silently discarded. The server supplies a recorded UTC time for the transfer response, not the save’s creation/acquisition time. This is displayed as the transfer date; it is not guessed from file modification time or the game’s clock suffix. Console `localtime()` is used where supported; unsupported/missing timestamps show **Date unavailable**.

For strict returns the original comparison is unchanged. For existing sources, the desktop requires the new route and records the actual fingerprint provided by the paired console for this operation; it does not pretend this was an imported historical original. The console rereads its current save before storing the incoming copy and its independent recovery file. The role-7 staging receipt must match the current transaction, incoming hash and that actual console baseline. Cached responses/receipts remain idempotent; v1/v2 response caches cannot be mixed.

Use updated desktop and 3DS builds together. An old desktop cannot serve `/link/receive`; the client asks for an update rather than silently downgrading the general-source workflow. Old clients can still use strict `/link/return`.

### SD records, retention and safe cleanup

The updated receiver uses:

- `transactions/<id>.dxr`: unchanged immutable 106-byte base record.
- `transactions/<id>.info`: 192-byte `DXI1` display record, containing recorded time, trainer, source and comparison flag, bound to the base-header hash and independently checksummed.
- `transactions/<id>.label`: user-confirmed 104-byte `DXL1` protected name, bound to the header and checksummed. Explicit rename replaces only display metadata after a verified temporary write. Failed/interrupted rename retains existing files; no save/recovery payload is overwritten.
- `transactions/<id>.deleted`: verified `DXD1` deletion marker preserving history. Deleted incoming copies cannot be used as restore inputs, even when an identical shared payload still exists.
- `payloads/<incoming-sha256>.bin`: verified incoming content, reused only when the entire file matches.
- `recovery/<console-sha256>.original.bin`: separately stored, verified pre-transfer console content. It is a different physical file from the incoming payload even if their hashes match. Repeated operations with the same baseline may reference the same protected recovery file.

Existing `staged/<id>.working.bin` and `recovery/<id>.original.bin` remain readable. An existing mismatched file is never silently replaced by a matching alternate. Older records have no invented dates, trainers or source history. Display metadata is validated for size, binding, checksum, bounded UTF-8 without controls, enum values and date range. These integrity hashes are not signed acquisition provenance; SD contents remain local user-controlled storage.

Identical content reuses verified binary files, while distinct transfer records retain distinct identities/recorded metadata. A duplicate notification appears after reception. The default active catalog budget is **64 records**, with bounded directory scans. This supersedes the original eight-copy admission limit for the updated receive route. The legacy helper remains for old-format compatibility. The app never automatically prunes history or recovery files.

**Delete received copy** requires explicit confirmation, a freshly matching record, verified recovery and no uncertain/incomplete restore history. Named copies require the same explicit permanent-delete confirmation. Durable deletion intent precedes cleanup; shared payloads stay while referenced, and canonical recovery files, original records and audit history are never deleted. Interrupted cleanup can leave extra files; it never silently repairs a damaged record or promises atomic deletion. Missing/corrupt recovery, changed records and uncertain metadata/history block cleanup. Recovery-only copies can still be named and retained.

At the 64-record safety budget, manual catalog archiving is required. Exit Link, copy the **entire** DexariumLink data directory to independent storage and verify it before moving anything. Shared payloads may be referenced by several records: do not move individual hashed files out from under remaining records. Retain the old complete directory on SD under a separate name and its verified external copy if starting a new catalog. The app does not delete an archived catalog or claim to browse multiple archived catalogs simultaneously. Automatic recovery-file deletion and automatic history pruning remain disabled.

### Verification for this redesign

- **Passed:** **141** affected .NET Link/diagnostic/integration tests. Includes existing encrypted pairing/upload behavior, strict return guards, general send with no Link history, explicit wrong/missing destination rejection, unknown-console baseline/metadata binding and all 14 extended native C/.NET receive layouts. Originals/source files/archives remain unchanged.
- **Passed:** navigation/tab checks; ARM syntax checks; `test-copies` for listing, recorded/missing dates, safe text, repeated transfers, content deduplication, independent recovery, naming/rename, deletion consent/references, stale records, insufficient space, missing backup, corrupted display metadata and interrupted audit protection.
- **Passed:** updated `test-return-network` end-to-end host receive flow and `test-send` upload/fragmented-response/disconnect regressions. The 39 mock-write + 21 production-lock restore tests also pass with the catalog read adapter. No personal saves are included in fixtures.
- **Built:** Apple Silicon desktop bundle, `.3dsx` and CIA. Existing quirc warnings remain; no new dependency/assets, screenshot campaign or repeated unchanged full-suite execution.
- **Unverified:** physical rendering, touch/button feel, system-font wrapping, timezone behavior, SD persistence/space/rename semantics, HOME handling on actual hardware, physical Wi-Fi transfers and all live restoration. No hardware success or atomic rollback is claimed.

### Manual hardware acceptance checklist

1. Update both the desktop bundle and either newly built 3DS launch format. Confirm the 3DS header says **0.17.0**. Use a disposable collection and independently backed-up disposable supported installed save. Keep valuable saves out of these tests.
2. Check L/R across Games, Connect, Transfer, Copies. On Transfer use D-pad, touch and X to select Send/Receive. Expect a visible selected label, contrasting border, readable three-line descriptions and a separate A review. B cancels before any copy starts.
3. Pair with the existing QR or six-digit manual flow. Send once from console: expect desktop review/approval, unchanged game and no duplicate import on a retry. Check ordinary warnings are readable; X/Advanced details exposes technical failure information only when requested.
4. In Desktop **Send save to 3DS**, choose a compatible source with **no Link history**, explicitly select its destination, and approve both general-source reviews. On 3DS Receive twice-A: expect checked reception, a separate recovery copy, live-game-unchanged text, disabled Restore and the Keep/View choices. A wrong game/card/format must reject without a live write.
5. Keep and name the copy. Open Copies after closing/restarting Link: expect target game, validated trainer when supplied, recorded transfer date/time, Desktop source and restoration-unavailable status. Older legacy records should say **Date unavailable**, not use their filesystem dates. Check local timezone display and readability in both `.3dsx` and CIA on available hardware.
6. Receive the same source twice, then another valid source for the same title. Expect distinct records grouped by game, a duplicate notice and reused matching payload files; the recovery file must remain separate. Export/copy SD files for independent hash comparison rather than editing them.
7. In Copies inspect details/recovery; cancel Delete with B and verify files remain. Explicitly delete one disposable received copy: expect its history/recovery retained and another copy sharing its payload still readable. Repeat with a named copy only if you intend permanent removal. Do not manually corrupt/erase the only recovery backup.
8. Exercise HOME → resume/close/relaunch during review and a disposable receive. Expect fresh confirmation after resume, responsive closure, no live-game change and retained partial/uncertain files after an interruption. A failed final receipt may still leave checked copies on SD; inspect them before retrying.

Return: launch format, title/type, firmware/homebrew environment, each passed/failed step, exact warning text, timestamp versus expected local time, independent original/recovery/incoming hash comparison, and any clipping/focus/touch issue. Share no pairing secrets or personal save binaries. Live restoration is **not** part of this acceptance build.
