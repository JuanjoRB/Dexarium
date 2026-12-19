# Development roadmap

## Task 006 · Bank

[Bank](POKEMON_BANK.md) and [international .pk1 workflows](POKEMON_IMPORT_EXPORT.md) shipped in the local Apple Silicon build. Synthetic verification passed across all five projects and both archive versions. Remaining qualification includes physical input, accessibility, large collections and broader producer samples. Undo, additional codecs, editing, trading and transfers remain outside this milestone.

## Task 005 · historical collection infrastructure

Implemented the [v2 archive](ARCHIVE_FORMAT.md), [migration](ARCHIVE_MIGRATION.md), [generation-independent collection model](POKEMON_DATA_MODEL.md) and [schema 2 catalog](DATABASE_SCHEMA.md). International Red/Blue capture is automatic on new v2 import and explicit v1 migration. Task 004 remains the desktop presentation. All 28 prior tests and 17 new regressions passed. The packaged application opened both archive versions with synthetic saves.

**Stop point.** The next Bank milestone still needs an approved interaction plan, independent entity import/export UI and codecs, filters, stable selection, user-directed storage operations, undo/recovery UX, load testing and accessible box navigation. Verify local sprite rights and further game adapters separately. No editing, trading, transfer or Bank screen is part of Task 005.

## Task 002 · historical status

The architecture and GPL distribution model are accepted. Phase 1 implemented the international Red/Blue analyzer, local sprites, native shell, verified originals and an early subset of Phase 4 for portable reopening. See [runtime verification](../README.md). Real producer qualification and interactive picker tests remain. Yellow, Green and Generation II are deferred under Task 002. Development stops here. Later phases require separate approval.

## Historical Phase 0 · review gate

Review [ADR 001](ARCHITECTURE.md), [audit](REPOSITORY_AUDIT.md), [matrix](GENERATION_SUPPORT_MATRIX.md), [format](ARCHIVE_FORMAT.md) and [license plan](LICENSING.md). The specific audit-only instruction defers the specification’s skeleton to Phase 1. Current deliverables are documents only. No upstream suite, game fixture or runtime compatibility test has run.

Resolve before implementation:

- Is GPL distribution acceptable for an in-process Core adapter? Which exact revision and package source will be approved?
- Can the first release show RB or GS with user-confirmed title, retaining detection evidence? Which languages and emulator producers are priorities?
- Who can supply dedicated legally obtained, nonpersonal test saves and independent expected values? Which may be redistributed?
- Should the first trading release simulate link-party mechanics or offer explicitly labeled archive swaps? What evidence is required for unlocks and clock state?
- Approve retention limits and minimum disk headroom before enabling destructive operations.

## Phase 1 · read-only Save Manager and Analyzer

After approval only. No edit, trade, migration or in-place export controls.

| Increment | Deliverable | Acceptance evidence |
|---|---|---|
| 1.1 | Pin .NET 10, create modular projects and xUnit suites. Start an offline Avalonia shell with Saves and report views. | arm64 build and launch, dependency boundary checks, no required network access |
| 1.2 | Add file picker and drag/drop, bounded reads, immutable originals, SHA-256 duplicate prompts, multiple saves per title, private snapshots and verified export to fresh paths. | Source hashes unchanged on success, cancellation, disk failure and duplicate import. Byte-identical export after restart. |
| 1.3 | Wrap Core and qualify international Red and Blue first. Show family, confidence, declared title, trainer ID/name, time, party, all boxes, seen and owned. | Compare against independent recorded game observations including active box, names and empty slots. Reject invalid lists and flag checksum failures. |
| 1.4 | Extend separately to Yellow, Japanese Red/Green/Blue/Yellow, GS and Crystal. Add Korean GS, Japanese and international layouts and specific RTC trailers as fixtures permit. | Report coverage per title/layout. Verify eggs, held items, badge regions, localized names and trailer bytes. Unsupported combinations remain disabled. |
| 1.5 | Persist snapshot-specific integrity and completion reports. Add badge and dex objectives first. Expose unknown postgame/story data explicitly. | Tests for zero coverage, partial profiles, impossible counts, stale reports and inferred versus confirmed evidence. No invented overall score. |

**Exit gate.** Demonstrate import, analysis, close, reopen and independent original export on Red and Blue. Record unqualified targets individually. Publish the exact coverage ledger and blockers. Never expand write scope to compensate for uncertain detection.

## Test and release discipline

Maintain one fixture ledger row per title, locale, producer, wrapper and revision with provenance, rights, SHA-256, size, expected family, trainer observations, party/box positions, dex counts and checksum status. Use dedicated test playthroughs, never personal saves. Use synthetic corruption and generated edge cases to supplement authorized real files. Require independently checked expected values, not only output from the engine under test.

For each later write capability test unchanged round trip, intentional edit, unexpected differences, checksum repair boundaries, reopen and destination acceptance on disposable copies. Cover protected/full slots, active box changes, invalid names, incompatible language, evolution, item loss, forbidden routes and stale plans. Inject failure before and after backup, each staged write, verification, replace and journal cleanup. Require either complete old or complete new state. Test ZIP traversal, duplicate paths, truncation, hash mismatch, catalog rebuild without SQLite and restore from a previous version.

## Later phases

| Phase | Outcome and gate |
|---|---|
| 2 · Bank | Stable identities, original variants, boxes, tags, search, independent export and Living Dex. Verify byte-identical duplicates remain distinct and variants retain lineage. |
| 3 · Trading | Start with Red/Blue preview, then GS/Crystal and eligible evolutions. Bring forward verified backups, journal and atomic workspace publication. If recovery fails, ship preview only. |
| 4 · Archive | New/open/save/save as/import/export, ZIP inventory, SQLite rebuild, verification, restore and migrations. Recover with standard tools and without catalog.sqlite. |
| 5 · Editor | Format-specific edits, before/after reports, legality evidence, undo/redo and reversible history. Test the complete first-release Red/Blue workflow from new archive through bank, trade, edit, backup, close and reopen. |
| 6 · III–V | Qualify each matrix row independently, including DS envelopes. Separate Time Capsule, Pal Park and Poké Transfer rule suites. Deny II→III. |
| 7 · Release | Package, sign and notarize macOS arm64. Verify source distribution, performance, offline operation, recovery, Windows and Linux portability. |

Before each phase publish a short plan. End with features, changed files, tests and results, limitations, outstanding work and safety findings. Stop progression on any critical integrity failure.
