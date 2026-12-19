# Derived SQLite catalog

database/catalog.sqlite is built in a temporary database with pooling disabled and foreign keys enabled. Portable JSON and binary files remain authoritative. Dexarium never runs SQL from an imported archive. Recovery of original data needs no database driver.

## Schema evolution

The historical v1 schema is a saves table. Early v1 files may have SQLite user_version 0. The manifest declares schema 1. New builds create the compatible table and set user_version to 1. For v2, SqliteCatalog.Build runs the V2 migration against this fresh projection in the same transaction. It renames saves to SaveFile, adds WorkingHash, creates the graph tables and indexes, and sets user_version to 2. The full graph is inserted and PRAGMA foreign_key_check must return no rows before commit. Closing before packing produces a standalone file. This is a rebuild migration, without in-place modification of an untrusted or original database.

## Tables

UUIDs are TEXT in standard dashed notation, dates are round-trip UTC strings, booleans use INTEGER and SHA-256 values use uppercase hexadecimal. Archive-level tables cover a single archive.

| Table | Key and purpose |
|---|---|
| ArchiveMetadata | Id primary key, graph creation time and schema version |
| SaveFile | Original save ID, first filename, manual game, format, trainer, trainer ID, SHA-256, optional retainedAs and effective working hash. The save UUID distinguishes deliberately separate profiles with identical bytes. Additional aliases stay in catalog.json. |
| Pokemon | Id primary key, Created, Status, Preferred, Tags JSON and Favorite. A deferred composite foreign key enforces that Preferred belongs to this identity. |
| PokemonRepresentation | Id primary key, PokemonId, Kind, parent, format, generation, game, species, form, full attributes JSON, payload hash, source save/box/slot |
| PokemonBinaryData | SHA-256 primary key, positive byte size and unique ZIP path. No BLOB column. |
| PokemonLocation | Id primary key, PokemonId, kind, Since, Until, optional slot and save IDs |
| PokemonHistory | Id primary key, action, time, identity and same-owner representation and endpoint references |
| StorageBox | Id primary key, name, positive capacity and Retired INTEGER NOT NULL DEFAULT 0. Retired rows preserve historical slot references |
| StorageSlot | Id primary key and unique (BoxId, Position) |
| MigrationHistory | At, FromVersion, ToVersion, SourceHash. Records actual archive migration events. |
| BackupHistory | At, Sha256 of the preceding archive. A digest does not establish continued availability of an external file. |

```mermaid
erDiagram
    Pokemon ||--|{ PokemonRepresentation : owns
    PokemonRepresentation o|--o{ PokemonRepresentation : parent
    PokemonBinaryData ||--o{ PokemonRepresentation : preserves
    SaveFile o|--o{ PokemonRepresentation : source
    Pokemon ||--|{ PokemonLocation : occupies
    StorageBox ||--|{ StorageSlot : contains
    StorageSlot o|--o{ PokemonLocation : history
    Pokemon ||--|{ PokemonHistory : records
    PokemonRepresentation ||--o{ PokemonHistory : concerns
    PokemonLocation o|--o{ PokemonHistory : endpoint
```

Partial unique indexes enforce a single original per identity, one active location per identity and a single live occupant per slot. Other indexes support species/form, source location and per-identity chronological history. Domain checks additionally enforce complete original coverage, ordered lineage, matching source references, contiguous occupancy intervals and position ordering.

## Verification

The synthetic suite checks user_version, foreign keys, slot count, payload deduplication and failed invalid updates. The packaged migration was also checked independently with SQLite integrity_check and foreign_key_check. At normal archive open Dexarium verifies inventory hashes and the SQLite header. It does not trust the embedded database for authoritative relationships. No repair or arbitrary SQL execution takes place on open.

Task 006 retains user_version 2. Rebuilding the derived catalog from an older v2 graph defaults boxes to active. Associations use existing representation, parent and history columns.
