# Pokémon preservation model · Tasks 005–006

## Identity and evidence

CollectionData is the portable graph. A Pokémon has a UUID, UTC creation timestamp, status, preferred representation UUID, optional tags and a favorite flag. Each acquisition mints a new identity, even when the same formatted bytes, trainer and nickname already exist. Only explicit association can attach an equal-format, equal-hash observation to an existing identity. An Associated representation references a parent on that identity. The preferred original remains unchanged. Repeated migrations preserve the source archive and save IDs but generate fresh collection-level IDs. Keep the migrated branch whose history you want to extend.

| Layer | Responsibility |
|---|---|
| Pokemon | Stable collection identity and display preference |
| PokemonRepresentation | UUID, identity, kind, parent, format descriptor, observed fields, original slot and SHA-256 reference |
| EntityFormat | Open format ID with optional generation number and game label. Unknown formats can remain opaque. |
| Attributes | Optional string species and form keys, original trainer and ID, nickname, level, nature, ability, moves, IV/EV maps, shiny flag, gender, held item and met data. Additional JSON properties survive round trips. |
| SourceSlot | Save UUID, box and one-based slot. Box zero denotes party for this adapter. |
| PokemonLocation | UUID, identity, kind, start and optional end time, with an optional slot or save reference |
| PokemonHistory | Timestamped event UUID, action, identity, representation and optional source/destination location IDs |
| StorageBox and StorageSlot | Named, optionally retired UUID boxes, each with a configurable number of ordered, stable UUID slots |

Each identity has exactly one Original. Converted and Edited representations must point to a preceding parent belonging to the same identity. Attach registers caller-supplied bytes and observations. No converter or editor runs. The original stays intact, and preferred display does not switch automatically. Publishing a revision rejects removal or replacement of a previously published representation. Matching hashes share one payload, regardless of identity. Never reconstruct a payload from its attributes.

## Operations

- Acquire accepts an explicit format and a nonempty byte span. It copies and hashes the bytes and creates a preferred original. A standalone acquisition starts in Archive with an Import event. Capture from a save records an OriginalSave observation followed by an Archive location and an Extraction event. The instantaneous observation documents a copy. The source Pokémon remains in its game.
- AddBox allocates one slot UUID per position, starting at one. A box has no generation-specific capacity assumption. Its capacity is the number of slots. Names and capacity are supplied at creation. There is no automatic resizing.
- Place takes a Pokémon UUID and a destination slot UUID. It rejects unknown, unchanged or occupied slots. Passing null removes a stored Pokémon back to Archive. Moving closes the old interval and opens the next at the same timestamp. Each identity has one current location and a live slot holds at most one identity.
- Actions currently emitted are Import, Extraction, RepresentationCreated, Storage, Movement Removal, Association, ExportOriginal and ExportPK1. Export records an event while keeping the current location. Existing save-file export is distinct from an entity export.
- To persist changes, work on a private graph, validate and publish with the expected archive digest, then reopen. ForAppend isolates additions to lists but shares existing records and payload arrays. Treat those as read-only. The write boundary checks hashes and prior representation data.

## Red/Blue binary layout

Only international raw gb-rb saves are enabled. Capture uses the existing adapter’s decoded occupied party and PC slots and copies bytes directly from the source. The current box comes from the live save area. Uninitialized inactive boxes are excluded. The source save, including discarded list space, unused bytes, stale mirrors and unrelated game data, remains separately recoverable.

| Format ID | Sequence in the entity file | Size |
|---|---|---|
| gb-rb-int-party-v1 | Species list byte, 44-byte party record, 11-byte OT field, 11-byte nickname field | 67 bytes |
| gb-rb-int-box-v1 | Species list byte, 33-byte stored record, 11-byte OT field, 11-byte nickname field | 56 bytes |

These are Dexarium raw component layouts. They are not standalone PKHeX .pk1 files. Internal species codes, padding, terminators and unmodeled fields are preserved without decoding and re-encoding. The whole-save hash and slot identify the context. The normalized observations use National species numbers as strings, four move ID strings (zero denotes an empty move), engine-reported level, trainer, TID, nickname and shiny DV pattern. Unsupported attributes remain null. A game label reflects what was known at capture and may be null. Later manual save labeling does not rewrite historical observations.

The storage graph requires no game engine to read opaque bytes. New interpretation or capture requires a compatible format adapter, declaration and fixture tests. See [archive layout](ARCHIVE_FORMAT.md) and [SQLite schema](DATABASE_SCHEMA.md).

## Universal preservation records

`UniversalPreservation.Prepare` produces extension attributes for caller-supplied derived bytes without attaching, selecting, moving or publishing anything. Callers must supply all referenced saves when validating a save-backed graph. `CollectionData.Validate` checks envelopes, identities, contexts, parent/original references and required payload hashes. It does not decode opaque entities or certify the supplied trainer observations. A future engine adapter must extract and validate those observations against the immutable source before enabling conversion.

`UniversalPreservation.Reconcile` is a read-only field comparison. Unchanged projected fields yield their remembered values; intermediate changes, missing values and unknown value extensions produce explicit conflicts. It returns observations, never a Pokémon payload, and provides no automatic write path. OT evidence is scoped to the original representation; name/TID matching never merges trainers. Original Gen I/II SID is absent. The stable existing Pokémon UUID remains independent of every game ID.

The preservation envelope lives in the existing extension-aware `Attributes.Additional` dictionary. Unknown envelope/context/trainer/field properties survive JSON round trips. Schema 1 does not change the enclosing v2 archive. The engine's Universal adapter separately prepares and verifies I–VII payloads, while the application pins each reviewed transaction and requires explicit consent. Edited children inherit other extension data, retaining the conversion envelope on the immutable parent it actually describes. See [the current policy and qualification scope](UNIVERSAL_TRANSFER_PLAN.md).

## Standalone acquisition format

The [pk1-int representation](POKEMON_IMPORT_EXPORT.md) stores the complete international 69-byte single-entry list. Its source slot is null. An export wrapper leaves the archived representation unchanged. Tags and favorites belong to the identity. Box retirement preserves completed location intervals.
