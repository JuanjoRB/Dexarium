# Pokémon import and export

## Import into a v2 Bank box

**From save** lists observations captured at save ingestion or migration. Select the source save and choose records. Placement reuses the archived identity, original representation, source save reference and party or PC position. **Move from working save** is the default. It removes selected records from the managed save in the same revision as Bank placement. Already stored identities keep their slots. At least one party member must remain. **Copy from original** leaves the working save unchanged. Both modes retain the immutable original.

Open the save in the Analyzer to **Export working** after moving or **Export original** at any time. Choose a fresh path. Moves are replayed from the original slot coordinates, then remaining records are compared byte-for-byte. The checksum handling follows the [Red/Blue save routines](https://github.com/pret/pokered/blob/master/engine/menus/save.asm) and [SRAM layout](https://github.com/pret/pokered/blob/master/ram/sram.asm).

**Import Pokémon** supports DS .pk4 (decrypted) and .ek4 (encrypted) records of 136 bytes for PC or 236 bytes for party. Generation V .pk5 (decrypted) and .ek5 (encrypted) records are 136 bytes for PC or 220 bytes for party. The importer checks the checksum and round-trip bytes. It also accepts 80-byte stored or 100-byte party .pk3 (decrypted) and .ek3 (encrypted) records. For international .pk1 it reads one or more files. PKHeX.Core validates the international single-entry list via PokeList1. Dexarium checks file extension, length, count, list terminator, matching species bytes, terminated names, species 1–151 and exact parse/serialize equality. These checks establish structural round trips only. Other standalone layouts and raw component files are unsupported. Original input bytes, acquisition time and normalized observations persist. Standalone filenames are review labels only.

A matching SHA-256 warns of equal bytes. Keep separate preserves independent acquisitions. Explicit association requires equal bytes and format and appends a representation to the chosen identity with its own provenance. A stored target retains its slot. Association leaves the source capture intact. Cancel before confirmation to discard the selection. A validation or placement failure rejects the batch.

## Export selected representations

Choose **Export**, a representation per selection, the output format and an existing parent directory.

| Source | Original export | Standalone export |
| --- | --- | --- |
| gb-rb-int-party-v1 | 67 bytes .bin | Add single-entry count and list terminator |
| gb-rb-int-box-v1 | 56 bytes .bin | Add list framing and 11 zero bytes after the 33-byte body |
| ds5-party / ds5-box | Encrypted .bin | Decrypted .pk5 or encrypted .ek5 at original length |
| pk5 / ek5 | Exact standalone bytes | .pk5 or .ek5 at original length |
| ds-party / ds-box | Encrypted .bin | Decrypted .pk4 or encrypted .ek4 at original length |
| pk4 / ek4 | Exact standalone bytes | .pk4 or .ek4 at original length |
| gba-party / gba-box | Encrypted .bin | Decrypted .pk3 retaining party or stored size |
| pk3 / ek3 | Exact standalone bytes | Decrypted .pk3 |
| pk1-int | 69 bytes .pk1 | Exact original .pk1 |

The 69-byte sequence is count 1, internal species, FF, 44-byte body, 11-byte OT and 11-byte nickname. The PC wrapper reserves party space without calculating stats. Wrapper output undergoes the same structural checks as import. It is a separate serialization. Use original export for preservation of the raw components.

Dexarium verifies the stored digest, writes new files with species, representation kind and UUID in a staging directory, flushes and hashes each file again. A unique Dexarium-UUID directory appears after the entire batch verifies. Failed history publication triggers retraction of the directory. A power loss between folder publication and archive update can leave an export without its history event. Keep the verified archive and check output before retrying.

## Synthetic evidence · 2026-12-14

- A save-free archive exported the same 69 bytes as the input. The native harness compared every byte. Independent shasum readings on input and output both gave `326EA980D4DE8D07A129BA6BC6E8CEEE5764B11237B6C74A35E86450C71292B0`.
- Comparing ZIP entries before and after Bank activity found two unchanged 32,768-byte saves, two unchanged 67-byte party records and three unchanged 56-byte PC records.
- Automated tests verified raw export digests, reimportable wrappers, failed publication rollback and independent reopening. Emulator loading, general legality and universal .pk1 compatibility remain unverified.
