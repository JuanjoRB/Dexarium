# Dexarium

**Universal Transfer** is an optional custom I–VII conversion mode with preserved original data, explicit synthetic-history consent and edit-aware restoration. Existing transfer rules remain separate. See [usage, restrictions and manual checks](docs/UNIVERSAL_TRANSFER.md).

Desktop Pokémon Bank for international 32 KiB Red, Blue, Yellow, Gold, Silver and Crystal saves, plus international GBA Ruby, Sapphire, Emerald, FireRed and LeafGreen saves and Nintendo DS Diamond, Pearl, Platinum, HeartGold, SoulSilver, Black, White, Black 2 and White 2 saves, plus decrypted Generation VI and VII Checkpoint exports. Originals stay immutable. [Transfers](docs/POKEMON_BANK.md#transfers--task-0063) update managed working saves. Runs offline with Avalonia and .NET 10. Licensed under [GPL-3.0-or-later](LICENSE). See [third-party notices](THIRD_PARTY_NOTICES.md).

At startup, Dexarium shows only the archive picker. Choose **Open archive**, **Create archive**, or a recent file. Successful opens are remembered locally in `~/.dexarium/recent-archives.json`, with the twelve most recent paths retained. The workspace appears after verification, and closing the archive returns to the picker. Recent-file history starts with this version.

## Dexarium Link

Load a .dexarium archive, then open **Devices → Start receiving** on a trusted private network. Choose the local Wi-Fi or Ethernet address, port (default 8000) and upload cap. Use Checkpoint’s wireless **Send** action or run `chlink send /path/to/main --to IP:PORT` and enter the displayed PIN when prompted. HTTP is unencrypted. Never forward this port.

The listener starts off. One PIN accepts one backup for five minutes and locks after five incorrect attempts. Success on the sender means received for local review. Repeating the same upload does not import it twice. A received preview stays in memory until approved, discarded or the app closes. Open a v2 archive to approve. Matching trainers use the existing conflict dialog. Sender metadata is self-reported.

Raw saves and ZIP backups with one candidate (`main`, .sav, .srm, .dsv or .dat) are accepted. Keep the complete ZIP locally when extra files are present. Limits are 32 entries and 2 MiB expanded. Extdata, remote restoration and outbound transfers are unavailable.

For standalone terminal reception, substitute your private address and a new output directory. Type `SAVE` after reviewing the incoming backup to write the original save, receipt and any original ZIP there. This command does not open an archive.

```sh
artifacts/Dexarium.app/Contents/MacOS/Dexarium.App --link 192.168.1.20 8000 "$HOME/Downloads/Dexarium-received"
```

For native 3DS pairing and transfer diagnostics, see the [Dexarium Link client guide](clients/3ds/README.md).

### Physical 3DS acceptance

1. Connect the computer and 3DS to the same trusted LAN. Use a Checkpoint build with wireless Send. Keep an independent copy of the backup.
2. Open a disposable v2 collection and start Link. Select an existing Pokémon backup in Checkpoint, choose Send and enter the displayed IP, port and PIN.
3. Confirm trainer, play time and title in Devices. Check that the save count is unchanged. Resend the same backup before approval. Expect a single preview.
4. Approve once. Reopen the collection and export the original into a new folder. Compare the exported and source files with `shasum -a 256 /path/to/source/main /path/to/export/main`.
5. Report Checkpoint version, title, sender result, preview count, import count and whether hashes match. Omit the PIN and personal data.

## Generation VII (3DS)

Import a decrypted Checkpoint `main` from Sun, Moon, Ultra Sun or Ultra Moon. Export the working copy as `main` into a separate backup folder. Dexarium checks every block and verifies the signature. PKHeX 26.12.2 rejected two of its own synthetic Ultra Moon signatures. When direct verification fails, Dexarium accepts only an exact byte match with a fresh PKHeX serialization. Console acceptance remains unverified. Battle-team members must leave their teams in game before editing or moving. Let's Go and PB7 are excluded.

The analyzer uses [PokeAPI regional numbers](https://github.com/PokeAPI/pokeapi/blob/master/data/v2/csv/pokemon_dex_numbers.csv) for the [original and updated Alola lists](https://github.com/PokeAPI/pokeapi/blob/master/data/v2/csv/pokedexes.csv). The Bank also tracks species outside those lists.

**Transfer to save** converts Gen VI Pokémon and confirmed international Virtual Console Gen I–II captures through PKHeX. Label the exact source title, move the original into the Bank and confirm the VC language. The archive keeps the original representation and records the conversion. VC conversion generates new IVs, ability, nature and encounter data. Review before accepting. Dexarium does not run Poké Transporter or certify acquisition. It applies conservative [event and move restrictions](https://bulbapedia.bulbagarden.net/wiki/Pok%C3%A9_Transporter), blocks held items on migration and rejects incompatible forms and reverse routes.

## Generation VI

Import the decrypted Checkpoint `main` from X/Y (0x65600 bytes) or Omega Ruby/Alpha Sapphire (0x76000 bytes) into a v2 collection. The save identifies the title. Export working data into a separate backup folder as `main`. Keep the original Checkpoint backup intact. Console-encrypted files, containers and direct hardware writes are unsupported.

Party and PC operations support .pk6 and .ek6, compatible Gen VI trades and one-way PKHeX archive conversion from Gen V. Remove items before migration. Eggs, linked Pokémon, temporary battle forms and incompatible target data are blocked. Conversion can change default name casing, memories, handler, PID, ribbons and PP. The archive keeps the source representation. Hardware restoration remains unverified.

## Generation V

Import a 512 KiB raw save or a DeSmuME .dsv with the 122-byte footer. Dexarium checks the Unova layout and stored version for the Atlas. **Export working** keeps the input wrapper. The Analyzer distinguishes Pokédex registrations through #649 from Pokémon currently held in the party, PC and Bank.

**Transfer to save** supports compatible Unova records and one-way Generation IV → V archive conversion. PKHeX converts an individual archived PK4 to PK5. Dexarium records the parent representation and conversion warning, then writes directly to a party or unlocked PC slot. It does not run an authentic Poké Transfer session or verify game progression. Remove held items and Generation IV HM moves before migrating. Eggs, Mail, spiky-eared Pichu, fused Kyurem and incompatible forms are blocked. Link trading, Battle Box, Day Care, DLC editing and reverse migration are outside this workflow.

## Generation IV

Open a v2 archive and import a 512 KiB DS save or a DeSmuME .dsv with its 122-byte footer. Choose the exact game for Diamond/Pearl and HeartGold/SoulSilver when known. **Export working** retains the input container. Use a disposable emulator profile for testing.

**Transfer to save** supports compatible Generation IV records and one-way Generation III → IV archive conversion. PKHeX supplies Pal Park encounter data. Dexarium writes one Pokémon directly to the chosen party or PC slot, without simulating cartridge pairing, progression, batches of six or the catching show. Original representations stay archived. Remove HM moves in Generation III first. Eggs, Mail, attached seals and unsupported forms can block transfers.

## Generation III

Use a v2 archive for 64 or 128 KiB GBA flash images. Dexarium preserves opaque prefix and suffix bytes up to 8 KiB combined when the flash boundary is unique. Wrapper-specific signatures and sidecars are unverified. Select the exact game in the Analyzer for shared Ruby/Sapphire and FireRed/LeafGreen layouts.

Transfers between these games move PK3 records offline. Game progression and link trading are outside this workflow. There is no Generation II to III route. Use PC storage for Deoxys. Eggs and Mail are read-only. **Export working** writes a separate copy.

## Archive version 2

Choose **Scan legality** in a save to check the current party and occupied PC slots. Select a result for details. Bank slots and both inspectors also show PKHeX results. **Valid** and **Valid\*** both pass PKHeX checks. The asterisk marks an advisory note, such as XP exactly at a level threshold after a Rare Candy. Select the Pokémon to see the reason. **Illegal** indicates a failed check, even if there are also notes. **Unavailable** covers unsupported data (including Generation II eggs) or an incomplete analysis. Checks are read-only and cannot prove authenticity.

Choose **Edit Pokémon** for one Bank member or a party or PC slot in an active v2 archive. Use **Preview** to review changes and legality, then **Accept changes** or **Discard**. To reverse a saved edit, reopen that Pokémon and choose **Undo last edit**. A Bank copy and its source slot have separate histories. Working edits never replace the imported file. Use **Export working** to play the updated save.

The editor supports international Generation I–VII records, including international .pk1 and GBA .pk3 or .ek3 and DS .pk4, .ek4, .pk5, .ek5 and 3DS .pk6, .ek6, .pk7 or .ek7 files. Eggs and Pokémon carrying Mail cannot be edited. Change either level or experience in one step. In Generations I and II, color, gender and Unown letters share DVs, so review linked stat changes before accepting.

Select one Bank Pokémon and choose **Legality fixes…** to preview suggested moves, correct existing Crystal or Generation III–V met data or try **Auto-legalize**. Review the changed fields, then accept or discard. A separate rebuild preview may be offered for an illegal result. Rebuilding creates a different encounter and can change identity and training. Accepted edits become the preferred Bank version for subsequent transfers. Export lets you choose earlier versions. Save scans remain read-only. Generations III–V have no destructive rebuild. Relearn, Ball, ribbon and trash-byte fixes are unavailable.

New archives preserve independent party and PC records alongside the original saves. Existing v1 archives stay at v1 until you [migrate to a separate destination](docs/ARCHIVE_MIGRATION.md). Open **Bank** (⌘5), create a box and choose **From save** or **Import Pokémon**. A standalone collection can start with an empty v2 archive. See the [Bank walkthrough and screenshots](docs/POKEMON_BANK.md) and [supported formats](docs/POKEMON_IMPORT_EXPORT.md).

```sh
artifacts/Dexarium.app/Contents/MacOS/Dexarium.App --migrate "input.dexarium" "new-v2.dexarium"
```

## Run on Apple Silicon

Use the .NET 10 SDK and macOS command line tools. The local self-contained build at artifacts/Dexarium.app can also be opened directly without the SDK. It is ad hoc signed for local testing, without notarization.

```sh
dotnet restore
dotnet build --no-restore
dotnet test --no-restore
dotnet run --project src/Dexarium.App
```

To package, run `sh scripts/bundle-macos.sh` and open artifacts/Dexarium.app. For an automated native window and sprite-render check run `artifacts/Dexarium.app/Contents/MacOS/Dexarium.App --smoke`. The smoke window closes automatically.

## Use

1. Create a **new** .dexarium file with ⌘N or open one with ⌘O. Operations never intentionally replace an existing archive on creation.
2. Drop one raw 32768-byte international save or import with ⌘I. Extensions such as .srm and .sav are hints only. Save states, padded files and RTC trailers are outside this milestone.
3. Select a save, review trainer, badges, party, PC and Pokédex. Label Red/Blue or Gold/Silver manually if known. Labels update archive metadata only. No universal progress score is assigned.
4. Export original with ⌘E to a new path. Import and label changes save automatically. Keep independent backups. Archives contain plaintext trainer data.

Settings switches between dark and light themes and displays local pack status and keyboard shortcuts. Use ⌘1–4 to navigate, ⌘F to search Saves or Pokédex, and select a save row or grid entry to open the analyzer. See the [UI gallery](docs/UI_REDESIGN.md). See [sprites](docs/SPRITE_ASSETS.md) for installation.

## Runtime verification and limits

The five xUnit projects use generated, nonpersonal binary fixtures from tests/Fixture.cs. Tests cover Bank operations, standalone import and export, synthetic family recognition, ambiguous labels, trainer and storage decoding, checksum and structure failures, capability separation, objective coverage, duplicates, SHA-256, corrupted ZIP entries, failed publication, sprite caching and exact export after reopening. The native smoke check additionally renders on arm64. No personal saves are required.

See the [Task 003 qualification record](docs/GENERATION_SUPPORT_MATRIX.md#task-003-preservation-qualification) for the real Red save restart, duplicate and export checks. Cartridge and Gambatte compatibility still require producer-specific confirmation. Use copies. International Yellow detection is heuristic. Japanese and Korean layouts and Generation III onward are unsupported. Main checksum validation does not authenticate arbitrary box data. Event flags are raw indexes. Interactive dialogs and drag/drop require manual desktop QA. Transfers are offline storage operations. They do not run link trades or trade evolutions.

See [architecture](docs/ARCHITECTURE.md), [format](docs/ARCHIVE_FORMAT.md), [matrix](docs/GENERATION_SUPPORT_MATRIX.md), [licensing](docs/LICENSING.md), [roadmap](docs/DEVELOPMENT_ROADMAP.md) and [Phase 0 audit](docs/REPOSITORY_AUDIT.md).

## Task 003 preservation check

**Passed** for one user-supplied Pokémon Red save. The packaged Apple Silicon app imported a disposable copy, exited, restarted, reopened the archive and exported all 32,768 bytes unchanged. The emulator and core remain unknown. **Requires manual verification** for in-game loading.

Matching generation, trainer ID and trainer name opens a conflict dialog. Choose the existing profile, then **Overwrite existing**, **Keep both** or **Cancel**. Identical originals also allow **Link filename** for new names. Overwrite preserves the old original and working copy in **Saves → Recover saves**.

Right-click a save or open its Analyzer. **Remove save** retains referenced profiles in **Recover saves**. **Delete permanently** removes the original and working payload from this archive, including for a profile selected in **Recover saves**. Pokémon already in the Bank are preserved. Transferred occupants of the deleted save move to **Bank → Restore**.

**Release** permanently deletes selected Bank records. **Remove from Bank** remains reversible. External files and other archives are separate. The normal previous-revision backup may still contain deleted data.

Updates retain one verified `<name>.previous.dexarium` per archive. Settings offers confirmed cleanup of verified legacy backups. See [recovery instructions](docs/ARCHIVE_FORMAT.md#recover-a-previous-revision).

### Manual checks still required

1. Copy the original files to an isolated folder. In Dexarium use ⌘N to create a fresh archive, ⌘I to select the copied .sav, then drop the .srm into the window. Confirm one profile and the duplicate prompt. Link the second filename.
2. Quit with ⌘Q, relaunch and open with ⌘O. Check both names and the values in the qualification record. Export with ⌘E to an unused filename. Run `shasum -a 256 original.sav exported.sav` and `cmp original.sav exported.sav` with the actual paths. Expect identical hashes and a zero exit status.
3. For emulator verification, use a legally obtained matching Pokémon Red ROM and a disposable emulator profile with an empty save directory. Record emulator, core, versions and ROM region. Close the emulator before copying the export under the ROM basename with the expected battery-save suffix. For RetroArch with Gambatte, check the configured core-specific saves directory and .srm naming. Disable automatic state loading and cloud synchronization for this test.
4. Start the ROM with that core, choose Continue and compare trainer, play time, badges, party and PC with the recorded values. Quit without saving. Keep the comparison export separate from the emulator’s writable copy. A Gambatte pass would establish only that configuration. Original-emulator confirmation requires knowing the original setup.

Working-save returns to Link can now be [staged on the 3DS SD card with a verified recovery copy](docs/LINK_RETURN.md). **Live restoration is disabled** pending disposable-hardware qualification; cartridge returns are blocked.
