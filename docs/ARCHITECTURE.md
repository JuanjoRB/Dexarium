# ADR 001 · Preservation-first desktop architecture

Accepted for Task 002. The implementation scope below supersedes the original phase schedule. See [audit](REPOSITORY_AUDIT.md), [support gates](GENERATION_SUPPORT_MATRIX.md) and [licensing](LICENSING.md).

## Decision

Use one offline desktop process with separately compiled modules. Start with macOS arm64. Keep file dialogs, signing, durable replacement and application paths behind platform services. No emulator, cloud account or Nintendo service is required.

| Choice | Fit and condition |
|---|---|
| C# and .NET 10 | Matches audited Core. Use immutable records and owned byte buffers. Pin SDK and engine. Verify arm64 publishing and avoid trimming until reflection paths are tested. |
| Avalonia UI and MVVM | Shared desktop UI with platform file pickers. Bind async commands to use cases. Prototype drag/drop, keyboard access, scaling and virtualized boxes on Apple Silicon. Confirm native-window expectations for custom-rendered controls. |
| SQLite | Local searchable catalog with transactions and constraints. Rebuild from portable data. Verify packaged native library on each OS. |
| ZIP-compatible .dexarium, JSON, SHA-256 | Independently recoverable with standard tools. Whole-file replacement costs disk/time. Stream payloads and preflight space for staging and rollback. |
| xUnit | Parameterized layout/rule tests and isolated filesystem integration suites. Serialize tests that touch global engine settings. Keep UI smoke tests separate. |

## Proposed project boundaries

Each row represents a project under src, mirrored by tests where applicable. Desktop composition root wires implementations. Dependencies point toward contracts and Domain. No external engine namespace crosses its adapter.

| Module | Owns | Direct dependencies or ports |
|---|---|---|
| Domain | Game hypotheses, evidence, snapshot, entity, variant, slot and transaction IDs, typed results | Base library only |
| PokemonEngine | IPokemonEngine probe, decode, inspect, serialize, convert and analyze contracts, immutable field descriptions | Domain |
| PokemonEngine.PKHeX | Maps private SaveFile/PKM objects to owned data, isolates globals and exceptions | PokemonEngine, PKHeX.Core only here |
| SaveAdapters | Envelope recognition, generation capabilities, title ambiguity, original and edited export | PokemonEngine contract, Domain |
| Validation | Structural findings, legality evidence and expected byte differences | Domain, PokemonEngine contract |
| Trading | Symmetric swap plan, evolution and item effects for each participant | Domain, versioned rule data |
| Transfer | Directed eligibility, conversion request, losses and provenance | Domain, PokemonEngine contract |
| Completion | Per-title objectives, coverage and historical reports | Domain |
| Application | Import, analyze, bank, preview, commit, rollback and cancellation use cases. Defines catalog, snapshot and backup ports | Domain, preceding contracts and pure policies |
| Storage | SQLite index, queries, unique constraints, rebuild | Application ports, SQLite provider |
| Archive | Manifest, payload inventory, writer lock, durable publish and migration | Application ports, filesystem |
| Backup | Verified snapshot sets, retention and staged restore | Application ports for bytes and hashes |
| Desktop | Avalonia views, view models, settings and composition | Application, concrete adapters only in startup |

Enforce project references and namespace tests. Use cases receive IDs and expected revisions. Return read-only projections with confirmed, inferred, user-declared or unavailable evidence and reason codes. Never return engine objects or writable shared memory.

## Data and operation contracts

- Archive owns many SaveFiles per Game. Each has an immutable original and a current SaveSnapshot pointer. Trainer observations belong to snapshots. SHA-256 detects equal bytes, never identity. Distinct Pokémon can be byte-identical.
- Pokémon owns immutable PokemonVariants with parent, format, language, source snapshot, slot, engine and rule versions. Preserve native bytes and contextual names. StorageBox and StorageSlot define positions. PokemonLocation records occupancy intervals. Enforce one live occupant per slot. Flag uncertain re-identification on reimport instead of auto-merging.
- Import reads bounded bytes once, hashes, probes envelope and family, checks integrity and extracts observations. Reject unknown or conflicting structures. Keep ambiguous titles unresolved until confirmed. Export originals by copying verified blobs to a new path.
- Game-specific profiles list objectives and weights. Report earned over measurable weight plus measured/total coverage. Withhold overall when coverage is partial or empty. For example, four verified badges of eight give 50% badges only. Separate seen/owned, collection, story and integrity. Record profile version and snapshot. Never treat unknown events as completed.
- Bank deposit distinguishes copying a preserved variant from moving an active occupant. Editing creates descendants with generation-specific field validation, undo/redo by revision and before/after diffs. Derive Living, Shiny and form views from locations and variants.
- Trade plans exchange two slots. Transfer plans distinguish official-rule migration, archive conversion and manual edit. Each preview includes both post-states, data losses, evolution, inventory and dex consequences. Require explicit acceptance of losses. No unsupported rule defaults to allow.

## Commit invariant

One writer per archive. Lock and recheck both source hashes, target occupancy and plan revision. Persist and reread a verified preimage set before mutation. Apply approved changes to private copies. Reparse both, compare against the approved diff and reject collateral changes. Stage all pointers, variants, reports, backup links and transaction record together. Publish using the [archive protocol](ARCHIVE_FORMAT.md). A SQLite commit alone cannot publish a trade. Recovery chooses a complete revision. Rollback appends a compensating transaction. Independent external exports cannot provide atomic pair replacement, so originals stay untouched.

Phase 1 publishes immutable originals directly into a verified archive. Require durable multi-save recovery before enabling Trading even if portable packaging ships later. Treat malformed inputs as untrusted. Bound allocation, isolate parser failures, redact trainer data and paths from diagnostics and keep processing offline.

## Implemented mapping · Task 002

Dexarium.slnx contains ten src projects and five xUnit suites. Domain defines neutral records and ports. Engine implements IPokemonEngine with PKHeX.Core 26.12.2. SaveAdapters validates raw packed lists and capability gates. Application.Library coordinates archive use cases. Infrastructure builds derived SQLite snapshots. Archive owns ZIP validation and atomic replacement. Completion.Kanto reports partial evidence. SpriteCatalog handles trusted embedded and optional local packs. Presentation.Workspace controls selection, status and navigation via property notifications. App composes the services, renders Avalonia views, dispatches commands and owns OS dialogs. Only Engine source imports PKHeX.Core types.

The embedded [registry](../assets/metadata/registry.json) catalogs generation numbers separately from game capabilities. Generations 1–9 are initial metadata. No maximum is encoded. Add generation entries and regional game rows with format, entity, recognized/readable/writable, entity read, trade, migration and profile fields. Routes start empty. Add a tested adapter and matching profile at composition before enabling another format. Species IDs are integers, forms are open string keys. Archive metadata uses string format IDs. The 151-species limit belongs solely to the Red/Blue reader. Future formats exceeding current ZIP limits require updated reader limits. No later-generation reader is implied.

Synchronous operations and full view refresh keep the first bounded workflow simple. Revisit responsiveness and keyboard focus retention with large libraries. Settings controls the local display theme and shows pack status and keyboard shortcuts. The native MacRenderClock probes CoreVideo before startup. When display links are unavailable, a version-specific Avalonia 11.3.23 binding uses a managed timer for the native window due to [upstream issue 18895](https://github.com/AvaloniaUI/Avalonia/issues/18895). Recheck reflection access and pixel tests on updates. Keep trimming off.

## Task 003 · preservation boundary

Library.Import returns a Duplicate proposal on a matching SHA-256. Workspace selects the existing save and offers an explicit association. A proposal carries the existing save ID, hash and incoming basename. Accepting rechecks the record before publishing aliases. Skip and repeated known names do not write. A digest identifies identical bytes at one point in time. The profile UUID, archive ID and user decision carry identity. Independent playthrough histories can use separate archives. Neither extension nor equality identifies an emulator.

ZipStore validates the staged candidate and existing revision, preserves a verified sibling recovery copy and uses a same-directory replacement. A failed open never triggers a repair. The lock guards cooperating local writers only. See [version 1 recovery](ARCHIVE_FORMAT.md#recover-a-previous-revision).

**Passed** for an arm64 desktop process restart using disposable real save copies. To reproduce with authorized disposable inputs, run these commands sequentially in a private working directory with fresh output paths. Set APP to the absolute path of the packaged Contents/MacOS/Dexarium.App executable.

```sh
"$APP" --smoke capture check.dexarium first.sav second.srm
"$APP" --smoke recover check.dexarium exported.sav
shasum -a 256 first.sav second.srm exported.sav
cmp first.sav exported.sav
```

Capture expects identical files with distinct basenames and explicitly links them for this test. Compare both process reports, profile IDs and analysis digests. The automation runs the native window, rendering check and Workspace actions. Native dialogs and physical user input **require manual verification**. The [results ledger](GENERATION_SUPPORT_MATRIX.md#task-003-preservation-qualification) distinguishes process and emulator evidence.

## Task 005 · collection infrastructure

The implemented [v2 format](ARCHIVE_FORMAT.md) supersedes the speculative archive draft. Task 005 introduced the collection graph.

- Domain.Collection carries version, original and optional working saves and a nullable CollectionData graph. Domain separates observed attributes, original binary references, representation ancestry, stable identities, slot occupancy and events. Graph validation is shared by archive read and write.
- Engine maps PKHeX observations to neutral nullable attributes. SaveAdapters.RedBlue implements IEntityCapture and copies exact occupied list components. The engine never reserializes the original for capture.
- Application.Library preserves the opened version, captures new v2 imports in a private append batch and exposes create-only Migrate. A failed batch does not add identities to the open session. App routes --migrate before initializing the desktop. The Task 004 window is unchanged.
- Archive.ZipStore dispatches by manifest and schema, retains v1 metadata bytes on migration, checks graph and payload integrity and verifies staged output before publication. Existing identities retain their original representations. A matching SHA-256 only deduplicates bytes.
- Infrastructure.SqliteCatalog applies the [versioned schema](DATABASE_SCHEMA.md) in a fresh transaction and writes a derived catalog. Portable recovery works without SQLite or PKHeX. The analyzer still needs the relevant engine adapter to open supported saves.

See [collection model](POKEMON_DATA_MODEL.md), [migration](ARCHIVE_MIGRATION.md) and [implementation plan](TASK_005_PLAN.md).

## Task 006 · [Bank](POKEMON_BANK.md)

The Avalonia shell handles selection gestures, dialogs and the inspector. Presentation.BankModel orders and filters normalized records. Application.Library coordinates deposits, moves, annotations and exports. IEntityCodec isolates PKHeX list parsing, naming and wrapper checks in Engine. SpriteCatalog resolves local artwork independently of game support.

A mutation operates on an isolated collection revision. Publication checks the previous archive digest, validates the graph and binaries, rebuilds SQLite transactionally and verifies the replacement. An unsuccessful batch leaves the live graph unchanged. The [export protocol](POKEMON_IMPORT_EXPORT.md) separately stages files and compensates for failed history publication. Export directories and archive replacements cannot commit atomically together.
