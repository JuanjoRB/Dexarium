# .dexarium · versions 1 and 2

New archives use version 2. Version 1 remains independently readable and writable. Use [explicit migration](ARCHIVE_MIGRATION.md) to produce a separate v2 file. The format has no engine, account or encryption requirement.

## Version 1 baseline

ZIP with UTF-8 JSON and no encryption. A reader can recover original saves without running Dexarium or loading SQLite.

- manifest.json contains Version (integer 1), ArchiveId (nonempty UUID), Schema (integer 1) and Files. Each inventory record has Path, Size in uncompressed bytes and Sha256 in uppercase hex. The ZIP comment is the uppercase SHA-256 of the manifest bytes. This detects incidental corruption, not deliberate replacement. Repacking can invalidate the comment.
- catalog.json is an array of records with Id, Filename, nullable Game (manual title), Format (gb-rb), Trainer, TrainerId and Hash. Optional Aliases contains additional distinct basenames with extensions. A missing or null field means no aliases. Filename always retains the first import. Aliases live in JSON and do not require a SQLite schema change. Older writers may drop this optional field, so use the current writer for linked names. Each Hash must match the original. Matching hashes require an explicit SeparateProfile flag on additional records. RetainedAs marks a removed or previous profile. These records keep their UUID, immutable original, optional working payload and graph references. Restore clears the marker. Use the current reader for archives containing these optional fields.
- saves/{Id}/original.bin contains the exact raw file. Match the UUID against catalog.json, verify size and both hashes, then copy the blob to a fresh filename. Never use untrusted filenames as output paths.
- database/catalog.sqlite is a standalone derived SQLite snapshot. Its saves table stores id, filename, game, format, trainer, trainerId and sha256. Dexarium verifies the file digest and signature but does not execute imported SQL. It rebuilds from metadata on publication.

The application rejects unknown inventory members and verifies each save through its adapter. Both versions allow a 64 MiB ZIP and up to 64 MiB expanded inventoried bytes, 1024 saves, a 4 MiB manifest, 1 MiB catalog.json and a 24 MiB SQLite projection. Version 1 allows 1026 inventory entries and 32 KiB per save. Entries are read in memory with no path extraction.

Creation requires a new path. Updates take a sibling lock, flush a unique sibling temporary file, reopen it, verify metadata and hashes, compare the current archive digest against the session revision and replace by same-directory rename. Export uses a separate staged copy with create-only publication. Use a local filesystem supporting atomic rename. The .lock sidecar persists. Its open file handle provides exclusion and the OS releases that handle when the process exits. A leftover .tmp is never promoted automatically. Phase 1 has no revision journal, disk-failure recovery guarantee, independent backup rotation or cross-machine writer coordination. Keep external backups. Never point multiple writers at one archive.

## Recover a previous revision

An update stages and verifies the new archive and a flushed copy of the current revision. After atomic publication and digest verification, Dexarium rotates the prior revision into `<name>.previous.dexarium`. An invalid or unrelated recovery file blocks rotation. An interruption can leave a separately verified `.tmp.recovery.dexarium` copy. Preserve that file for inspection. Exporting saves leaves the archive untouched. Pokémon export appends only export events and leaves the previous copy alone.

**Settings → Clean up legacy backups** asks for confirmation. The active v2 archive and its previous copy must verify first. Only hash-named files matching this collection’s recorded revisions, archive ID, version and digest are eligible. If only legacy files exist, wait for the next normal archive update to establish the readable backup. Keep independent backups and protect the entire folder as private data.

On failure, stop other writers. Keep the damaged destination and any staging files untouched. For legacy hash-named files, check backup hashes against their filenames with `shasum -a 256`. Choose the desired known-good revision, copy it to a new .dexarium path and open that copy for verification. Check expected trainer, save count and labels before continuing. An initial empty archive can also have a backup. Do not replace a damaged file with an assumed repair. A crash during first creation may leave only staging files. Retry from the original in a fresh archive.

Task 003 tests **Passed** for rejected corruption, interrupted staging, previous-version recovery and existing-file protection. Full results and scope appear in the [qualification ledger](GENERATION_SUPPORT_MATRIX.md#task-003-preservation-qualification).

## Version 2 · collection infrastructure

Version and Schema must both equal 2. The ZIP comment, digest convention and inventory rules from v1 continue to apply. Entries have no leading slash. Each inventory size describes uncompressed bytes. A reader must reject missing and unlisted entries, mismatched digests, duplicated names and unsupported version/schema combinations. The archive does not authenticate its author.

| Entry | Meaning |
|---|---|
| manifest.json | Version, ArchiveId, Schema and Files. Its own hash is in the ZIP comment. |
| catalog.json | Same portable save array as v1. Migration copies the exact bytes even for older archives omitting Aliases. Unknown save metadata fields are retained. |
| saves/{uuid}/original.bin | Untouched imported binary for each save. Existing save hashes cannot be replaced on update. |
| saves/{uuid}/working.bin | Optional distinct working bytes. If absent, the original is the effective working copy. Analysis and working export use the managed revision. Original export always uses original.bin. |
| collection.json | Created timestamp and arrays Pokemon, Representations, Boxes, Locations, History, Migrations and Backups. Empty arrays are valid. Archives can contain Pokémon without saves. |
| entities/{SHA256}.bin | Raw payload keyed by uppercase SHA-256. Multiple representations or identities may reference one entry. Every graph reference must resolve and every payload must be referenced. |
| database/catalog.sqlite | Rebuildable schema 2 [catalog](DATABASE_SCHEMA.md). No duplicate entity BLOBs. |

The version 2 reader accepts up to 16,000 inventory entries, 24 MiB collection.json and 16 MiB per individual binary, subject to the common total limits. These implementation limits do not define generation support. Unsupported structural properties fail closed. The normalized attribute object and save metadata allow extension properties. A future reader can recover unrecognized entity formats by copying verified bytes without interpreting them.

### Independent recovery

1. Use a safe ZIP reader to validate the manifest hash and inventory before trusting entry names. Read entries by exact key. Do not extract arbitrary paths.
2. For saves, follow catalog.json Id and compare the payload digest with Hash. For Pokémon, find the desired UUID in Pokemon and choose its Original representation by PokemonId and Kind. Preferred may point to a different representation.
3. Retrieve entities/{Sha256}.bin, verify the hash against both the inventory and the representation, and keep the format descriptor, attributes, parent and source references alongside it. The [data model](POKEMON_DATA_MODEL.md) describes the two Red/Blue layouts. Normalized fields alone cannot restore the original.
4. Backups records the preceding archive digest and timestamp on successful updates. Resolve the sibling filename as described above. Older revisions are independent files. Migrations records source version, destination version, timestamp and source digest.

Verification included v1 coexistence, v2 mixed metadata, raw entity recovery without SQLite, separate working bytes, corrupted payload rejection, immutable representation enforcement and synthetic migration. See [migration tests](ARCHIVE_MIGRATION.md).

## Task 006 · v2 collection additions

Bank uses the existing inventory and content-addressed binaries. Older v2 boxes default to active. Retired boxes remain available for location history. Associated representations retain parent links and shared bytes. Use the current reader for archives containing these additions. Compatibility with older executables reading new records is unverified. V1 requires migration to a separate v2 destination for Bank use.


## Universal preservation records

The Universal destination context may contain `itemCustody`, an array of schema-1 records. Each binds an acquisition representation, historical item ID/generation/name and deterministic token to this Pokémon's actual ancestry. State is `Attached`, `MetadataOnly`, `BagDeposited` or `Unknown`; attached records also identify the current format generation and item ID. Tokens are unique and at most one item is attached. Historical values never alone authorize restoring inventory. Domain validation rejects malformed/unsupported custody, foreign acquisitions, invalid tokens and wrong attached contexts. These records are covered by the existing immutable Universal-envelope digest and ordinary archive staging/reopen validation; no outer format migration is introduced. Current code emits no Bag-deposit transition, because inventory-event replay is not implemented.

The ZIP remains v2/schema 2. An optional `dexarium.universal-transfer` property inside a representation's `Attributes` holds a separately versioned schema-1 envelope. It binds the stable Pokémon UUID, immutable Original and parent UUID/hash, result hash, versioned game contexts, policy/engine versions, deterministic seed, scoped original-trainer evidence and displaced-field observations. Existing `entities/{SHA256}.bin` entries remain the authoritative raw data. There is no duplicate original payload or detached sidecar requirement.

Readers verify the envelope digest and graph bindings. Unsupported preservation schemas fail explicitly. Unknown policies and extension fields can be retained and recovered, but an unknown policy cannot execute restoration. Restoration planning requires verified original/result bytes and the actual descendant lineage; edited or missing destination fields require a decision. A present null field is distinct from an absent field. The envelope hash detects corruption, not trusted authorship. Published envelopes are immutable because they belong to immutable representations.

Old archives without the property remain unchanged; no automatic migration or conversion runs. Current Universal adapters implement conditional custom I–VII conversion, with explicit consent and immutable source evidence. The envelope itself is not a game-acceptance guarantee. See [usage and restrictions](UNIVERSAL_TRANSFER.md) and [the audited plan](UNIVERSAL_TRANSFER_PLAN.md). Use the current application for these records; legacy writers do not understand their hash-bound editing semantics.

## Confirmed deletion behavior

Permanent save deletion drops both save payloads and unused automatic captures. Surviving provenance can reference a deleted save by ID and game only. The SQLite projection marks that reference Deleted. Transferred occupants enter Bank Restore. Release prunes Bank history and unshared binaries. Copies still present in saves retain their original extraction. ReleasedSlots keeps only the slot coordinates and digest needed to replay a removal from a working save.

The writer replays the confirmed operation against the verified prior revision before publishing. Standard backup rotation applies. External files and earlier copies can still contain deleted data.
