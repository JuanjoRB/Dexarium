# Migrating a Dexarium v1 archive

Migration is explicit, local and create-only. The application opens both versions. New archives use v2. Opening, importing into or labeling a v1 archive keeps that file at v1. To preserve an untouched v1 source, run migration before making any such changes.

## macOS

Close other writers. Keep a separate backup. From the project root run the following with your own paths. Use a new destination on a local filesystem.

```sh
app="artifacts/Dexarium.app/Contents/MacOS/Dexarium.App"
source="$HOME/Documents/Collection.dexarium"
destination="$HOME/Documents/Collection-v2.dexarium"
shasum -a 256 "$source"
"$app" --migrate "$source" "$destination"
shasum -a 256 "$source"
```

With the .NET 10 SDK, the equivalent command is `dotnet run --project src/Dexarium.App -- --migrate "$source" "$destination"`. A successful command exits zero and reports a verified new v2 archive. Failure returns a nonzero status. Both source digests must match. Use ⌘O to open the output, compare trainers and counts, then export an original to a fresh path and verify its SHA-256. Older Dexarium builds need the retained v1 file.

## Transaction and failure boundaries

1. Require a new .dexarium output path. Validate ZIP membership, sizes, hashes, manifest version, references, original save structure and trainer observations in an isolated Library session.
2. Preserve the archive UUID, save UUIDs, original metadata, filenames, aliases, raw catalog.json and every original binary. Build a new graph and record the UTC migration time, versions and source file SHA-256. The v2 creation time describes graph creation. No historical timestamps are inferred.
3. Capture supported party and PC members independently. Distinct source slots stay separate even when bytes match. Build the [schema 2 projection](DATABASE_SCHEMA.md). Recheck the source digest before publication.
4. Write a temporary sibling ZIP and flush. Reopen and compare versions, graph, metadata and save binaries. Verify all independent payload hashes. Publish with a create-only move. No migration step writes to the source.
5. On failure retain the source and any existing destination. An exception cleans up staging. An abrupt process exit may leave a temporary sibling or lock sidecar. Neither is a published archive. Investigate the failure and retry with a new path.

## Compatibility limits and tests

Universal preservation uses a schema-1 envelope inside the existing v2 attribute-extension mechanism. It does not change ZIP version/schema, automatically modify a v2 archive on open, synthesize past conversion evidence or add a second migration. Legacy v2 archives remain readable without the envelope. Existing v1→v2 migration remains the prerequisite for collection features; its original-byte and failure-recovery guarantees still apply. Unsupported Universal schemas are rejected rather than silently repaired. See [Universal Transfer](UNIVERSAL_TRANSFER_PLAN.md) for the current implementation boundary.

- The CLI handles implemented v1 Red/Blue archives. It rejects unknown versions, unsupported save parsers, unsupported structural extensions, corrupted data, existing targets and v2 input. See [limits](ARCHIVE_FORMAT.md). Larger graphs can exceed the v2 caps even when v1 fits.
- The original database is a derived index. It is rebuilt, not copied. Nonstandard private SQL extensions and external backups are not migrated. Keep v1 independently. Historical activity is not synthesized.
- A pre-alias synthetic v1 archive produced by the earlier app migrated successfully. Independent inspection verified unchanged source, byte-identical catalog.json and two original saves, five captured entities, manifest hashes, SQLite schema 2, integrity and zero foreign-key violations. Desktop smoke checks passed on v1 and v2. Regression tests cover simulated catalog failure, corrupt input, existing targets, unknown JSON metadata and missing optional fields.
- No Bank screen, editor, trade, transfer, automatic conversion, in-place upgrade or downgrade is provided.
