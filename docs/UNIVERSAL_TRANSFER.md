# Universal Transfer

Universal is an optional **custom conversion** between supported Generation I–VII saves. It is separate from existing transfer rules and authentic trades. A structurally valid custom Pokémon may fail official encounter checks; passing those checks does not prove legitimate acquisition. Generation VIII+ contexts are not implemented.

## Review and transfer

1. Keep independent backups. Open a collection, import the source and destination saves, and label shared-layout games in the Analyzer when their exact titles are known.
2. Move the selected Pokémon from its working save into the Bank. Keep at least one non-egg party member. This explicitly changes the managed working copy; the imported original stays immutable.
3. Choose **Transfer to save**, or **Return to origin** for its original save. Select **Universal Transfer · custom conversion**, the destination and an empty party/PC location. Existing transfer rules remain the default.
4. Read the proposed changes. The preview names any synthetic origin/location, explains generated traits and training changes, separates structural checks from official encounter checks, and shows before/after values. Synthetic values are compatibility records, never claims about the real capture.
5. If the Pokémon was edited, choose each offered later or earlier value. Later training values are shown in destination units. Incompatible choices block the transfer. A prior edit that cannot be fully explained at byte level also blocks restoration.
6. Check the separate consent checkbox only if you approve. **Cancel** leaves the Bank and both working saves as they were when the dialog opened. Changing the destination or choices clears consent. Commit verifies the new save and publishes the Bank/location/history changes together.
7. Use the destination Analyzer's **Export working** to a new path. Exporting the source save's **original** still returns its exact imported bytes. Loading the working export in a game is a separate manual qualification step.

The Bank Inspector's **History → Remembered conversion values** shows the conversion and its retained values. Original Trainer evidence is separate from the receiving save owner. Never infer one from the other's name or ID.

## What Dexarium remembers

The archive retains the stable Pokémon identity, immutable original entity, every derived representation, verified hashes, parent lineage, raw original-trainer encoding and versioned conversion records. Content-addressed payloads share storage when bytes match. A conversion record describes displaced fields and which values were generated or explicitly selected.

Gen I/II have no original secret trainer ID. A newly needed SID is marked generated; an existing known SID is recovered from lineage rather than replaced. Other missing traits and English as an international-language compatibility assumption are disclosed. A later format cannot recover that evidence from an exported older Pokémon alone: **keep the `.dexarium` archive**.

An unchanged return to an already stored format can recover its original entity bytes. Newer edits require explicit reconciliation. When an unedited older hop has a richer preserved ancestor, its known modern values can be recovered even for a new target format. If that older record was edited, first return to the already represented generation and resolve its edits. An imported detached file gets a new identity; Dexarium does not guess a match from trainer names or IDs.

## Limits

- Species and actual form identity must exist in the destination. Same numeric form indices with different meanings are blocked. Temporary/fused, Totem and other adapter-excluded forms remain unavailable. Gen III Deoxys party placement is blocked; PC storage is required.
- Unsupported moves, items, Mail, seals, Eggs, encoding, protected slots and full storage block the operation. Moves/forms are never silently replaced. Remove incompatible items/moves explicitly if you want to try again.
- Older talent/training mappings are custom, bounded policies, not official conversion rules. Some shiny/gender/form combinations are mathematically incompatible and remain blocked.
- Unknown policy, engine or adapter versions cannot execute conversion. Missing/corrupt preservation data cannot promise exact restoration. Existing empty/uninitialized-save restrictions remain in force.
- Qualification uses representative synthetic Pokémon, 49 generation-direction samples and 28 game contexts. It is not exhaustive testing of every Pokémon or every pair of game titles. Emulator/hardware behavior remains unverified.

## Manual acceptance

Use disposable copies and a disposable archive. No automated test uses personal saves.

1. Import two supported saves, with at least one remaining party member each. Record the source's Pokémon OT, ID, traits and the SHA-256 of its original save. Make a PC-to-Bank move.
2. Open Universal preview and cancel. Expect the Pokémon to remain in Bank and no further working-save or archive change from opening/cancelling the preview. Confirm the button is disabled before consent. Test keyboard navigation and both themes.
3. Preview a later-born Pokémon entering an earlier game. Expect the preserved origin and the exact synthetic destination values to be stated. For Gen III the compatibility location is `(Fateful Encounter)`, explicitly **not** evidence of an event; code 0 is not used because it means Littleroot Town. Decline first, then approve only in the disposable archive.
4. Close and reopen Dexarium. Expect one active location for the stored identity and a readable conversion history. Export the original source save and compare its hash with step 1. Export the destination working save to a fresh path and load it in the matching emulator/game. Check the Pokémon, its OT/ID and disclosed changes. Keep originals untouched.
5. Move the same Pokémon from that destination working save back into Bank. Return through Universal to the original game. With matching party/PC entity layout and no edits, expect the remembered entity values to return. Working-save bytes may differ because of storage position and checksums; original-save export must still match.
6. Repeat with an intermediate nickname edit. Expect explicit earlier/later choices. Cancel them once, then choose the intended value and verify both versions remain in history.

Return the game pair, source/target formats, theme, selected choices, expected/actual Pokémon details, original-save hash comparison and emulator/hardware load result. Report exact error text if a route is blocked. Do not claim hardware acceptance solely from successful import or compilation.

Implementation and schema details are in [the audited plan](UNIVERSAL_TRANSFER_PLAN.md) and [archive format](ARCHIVE_FORMAT.md).
