# Pokémon Bank · Task 006

Open or create a v2 archive and choose **Bank** (⌘5). For v1, [migrate a copy](ARCHIVE_MIGRATION.md) first. A standalone collection needs no save.

![Bank and inspector with synthetic records](ui/bank/inspector-061.png)

## Living Dex

Open **Pokédex** (⌘3) and choose **National Living Dex**, **Shiny Living Dex** or **Form collection**. The default scope includes occupied Bank slots and the current party and PC of each active save. Choose **Bank only** to exclude saves. Eggs, removed entries, previous versions and recovery copies do not count.

National and Shiny count each species once. Forms count each species and form pair once, including the base form, using PKHeX form labels and excluding battle-only forms. The Form collection list displays only species with an eligible alternate form or a PKHeX-marked distinct male/female appearance. Distinct genders appear as separate display rows; this display-only distinction does not change form counts, which remain one per species/form pair. Generations follow the species’ National debut. Targets span the full registry regardless of current save support, shiny availability or installed sprites.

Silver **Registered** means at least one active save records the species as caught. Seen alone does not count. Gold **Collected** requires a live copy in the selected scope. A gold star marks **Living Dex complete** for a species with every tracked form present. One copy completes a single-form species. In Shiny mode, only shiny copies qualify. Registration always applies to the species, regardless of form, shininess or Bank scope.

Choose a generation to narrow the three progress meters. **Missing** includes registered species without a current copy. **Unregistered** shows entries with neither a catch record nor a matching copy. Select a location to inspect a Pokémon. **Game Pokédex** shows seen and caught flags for one save alongside the collection details.

## Organize

1. Choose **New box**. Set a name and capacity from 1 to 1,000 slots. The default is 30. To change capacity later, create another box and move the occupants.
2. Use **From save** for supported international Generation I and II saves, or **Import .pk1** for standalone records. Check the desired rows and review duplicate decisions before confirming. See [binary formats and safety](POKEMON_IMPORT_EXPORT.md).
3. Select an occupied slot. Command-click toggles individual records and Shift extends a range. Use arrow keys in the grid, Shift with arrows for ranges, ⌘A for visible occupants and Escape to clear. The inspector shows one record and indicates when actions affect multiple records.
4. Drag to a free slot or destination tab, or choose **Move**. Placement uses free slots in order from the requested position. A single selection can swap with an occupied destination after confirmation. Multi-moves require a free starting slot and sufficient space. Deleting an occupied box offers to relocate all occupants first. Historical slot references survive deletion.
5. **Remove from Bank** frees slots after confirmation. Use **Restore** in the box tabs to return a record to the current box. Removal preserves all evidence and leaves working saves unchanged. **Release** deletes selected Bank records and history after confirmation, including from the Restore dialog. A copy still in a source save remains available for a new import.
6. Use the inspector or context menu for favorites, comma-separated tags and export. Setting tags replaces the selected records’ tag lists. Use search across boxes for species, nickname or tag. Combine game, generation, gender, shiny and favorite filters. Sort by National number, level or newest acquisition. Clear filters and return to slot order for physical positions.

[Multi-selection](ui/bank/multi.png) · [History and representations](ui/bank/history.png) · [Compact window](ui/bank/compact.png) · [Duplicate review](ui/bank/import.png)

The inspector reads normalized observations. A save game label may be user supplied. A shiny DV pattern describes captured values. Unknown origin, gender, nature, ability or met information stays unknown. Only the project placeholder ships. See [local sprite packs](SPRITE_ASSETS.md).

## Transfers · Task 006.3

The transfer dialog now also offers **Universal Transfer · custom conversion**. It supports conditional I–VII conversions with separate consent, preserved originals, explicit synthetic-history disclosures and choices for intermediate edits. Existing transfer rules remain the default. Read [the Universal guide](UNIVERSAL_TRANSFER.md) before using it; no official reverse migration or detached-file restoration is implied.

1. Import two distinct, supported raw 32 KiB saves into one v2 archive. Label each game when known. Red and Blue share a layout, as do Gold and Silver.
2. Choose **From save → Move from working save**. Keep a non-egg party member. Copy mode leaves the source in place.
3. Select one Bank Pokémon. **Transfer to save** lists other registered saves. **Return to origin** targets its source and blocks duplication if the original remains there. Pick party or a PC box. Review the next slot, conversion effects and capacity before confirming.
4. Reopen the archive. In each changed save’s Analyzer, use **Export working** to a fresh path. Keep **Export original** for preservation. To withdraw a transferred Pokémon, use **From save** on the destination.

The transfer records a new representation with its parent, a working-save location, the destination save, box, position at arrival, timestamp and preview warning. The working list may compact later. The current app replays original removals and active arrivals and checks the resulting bytes on reopen. Keep a backup before opening newer archives in earlier versions.

See [verified routes and exclusions](GENERATION_SUPPORT_MATRIX.md#task-0063--bank-transfers). Only the selected record is converted. Save progression, Pokédex flags, link events and trade evolutions are outside this operation.

## Task 006.1 verification

All 63 automated tests passed with no skips. Native synthetic checks covered [destination preview](ui/bank/occupied-061.png), confirmed swap, removal, restoration and a working-save move. The packaged arm64 app reopened the changed archive and its previous revision. Real-save emulator loading and physical dragging remain unverified.

## Task 006 qualification · 2026-12-14

| Check | Result |
| --- | --- |
| Five xUnit projects | Passed · 56 tests, zero skipped, zero build warnings |
| Native Avalonia restart | Passed · separate processes recovered 12 occupants and the favorite flag. Navigation, Shift selection and cancellation of duplicate review passed. |
| Packaged arm64 app | Passed · strict ad hoc signature check and smoke runs on synthetic v1, pre-Bank v2, populated v2 and save-free v2 with one occupant |
| Box lifecycle, slot movement, duplicate decisions, metadata and provenance, search, import, export, sprite lookup and failure rollback | Passed in synthetic automated tests |
| Physical pointer drag, native file pickers, accessibility and large collection performance | Requires manual verification |

The bundle is locally signed. No personal records or third-party Pokémon art were used. At Task 006, editing, trading and generation transfers were disabled.
