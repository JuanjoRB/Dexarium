# Task 005 implementation plan

The v1 writer regenerates a single saves table from catalog.json and validates a ZIP inventory. Reusing the same publication path for migration could overwrite v1. Deserializing only known fields could drop unfamiliar metadata. Deduplicating by slot or by bytes could merge unrelated Pokémon.

1. Add portable identities, immutable representation lineage, normalized observations and separate binary payloads. Enforce location and history invariants before publication.
2. Extend the ZIP reader and writer with explicit 1/1 and 2/2 dispatch. Keep opened v1 archives on v1, create v2 by default and use a separate create-only migration destination.
3. Migrate the derived SQLite schema transactionally. Never execute user-supplied catalog SQL. Index references to portable payloads.
4. Capture original occupied Red/Blue party and PC records directly through a format adapter. Avoid inferred identity across slots.
5. Exercise synthetic v1 compatibility, migration failure, integrity, independent entities, box movement and legacy regressions. Document limits and verify the packaged app.
