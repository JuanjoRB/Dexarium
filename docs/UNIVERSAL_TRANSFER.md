# Universal Transfer

Universal is an optional **custom conversion** between supported Generation I–VII saves. It is separate from existing transfer rules and authentic trades. A structurally valid custom Pokémon may fail official encounter checks; passing those checks does not prove legitimate acquisition. Generation VIII+ contexts are not implemented.

## Review and transfer

1. Keep independent backups. Open a collection, import the source and destination saves, and label shared-layout games in the Analyzer when their exact titles are known.
2. Move the selected Pokémon from its working save into the Bank. Keep at least one non-egg party member. This explicitly changes the managed working copy; the imported original stays immutable.
3. Choose **Transfer to save**, or **Return to origin** for its original save. Select **Universal Transfer · custom conversion**, the destination and an empty party/PC location. Existing transfer rules remain the default.
4. Read the proposed changes. The preview names any synthetic origin/location, explains generated traits and training changes, separates structural checks from official encounter checks, and shows before/after values. Synthetic values are compatibility records, never claims about the real capture.
5. If the Pokémon was edited, choose each offered later or earlier value. Later training values are shown in destination units. Incompatible choices block the transfer. A prior edit that cannot be fully explained at byte level also blocks restoration.
6. Review **Moves · before and after**. Conflicts name the actual moves and distinguish unavailable moves, unsupported learning routes/levels, and unverified history. Choose a replacement, use **Suggest available replacements** and review its choices, explicitly empty a slot, or cancel. Keeping an unverified history requires its separate dropdown choice. At least one usable move must remain when emptying slots. Changing any choice recalculates compatibility and clears consent.
7. Check the separate consent checkbox only if you approve. **Cancel** leaves the Bank and both working saves as they were when the dialog opened. Changing the destination or choices clears consent. Commit verifies the new save and publishes the Bank/location/history changes together.
8. Use the destination Analyzer's **Export working** to a new path. Exporting the source save's **original** still returns its exact imported bytes. Loading the working export in a game is a separate manual qualification step.

The Bank Inspector's **History → Remembered conversion values** shows the conversion and its retained values. Original Trainer evidence is separate from the receiving save owner. Never infer one from the other's name or ID.

## What Dexarium remembers

The archive retains the stable Pokémon identity, immutable original entity, every derived representation, verified hashes, parent lineage, raw original-trainer encoding and versioned conversion records. Content-addressed payloads share storage when bytes match. A conversion record describes displaced fields and which values were generated or explicitly selected.

Gen I/II have no original secret trainer ID. A newly needed SID is marked generated; an existing known SID is recovered from lineage rather than replaced. Other missing traits and English as an international-language compatibility assumption are disclosed. A later format cannot recover that evidence from an exported older Pokémon alone: **keep the `.dexarium` archive**.

An unchanged return to an already stored format can recover its original entity bytes. Newer edits require explicit reconciliation. When an unedited older hop has a richer preserved ancestor, its known modern values can be recovered even for a new target format. If that older record was edited, first return to the already represented generation and resolve its edits. An imported detached file gets a new identity; Dexarium does not guess a match from trainer names or IDs.

Move choices retain original IDs, PP, PP Ups, relearn moves and encounter/history values in immutable representation bytes. The destination context's versioned `moveResolution` extension records named before/after choices, reasons, original use counts and final slots. Replacements get full base PP and zero PP Ups; retained moves keep use counts within destination limits. Explicitly emptied slots compact remaining moves together with their PP. On return, unchanged conversions restore remembered moves; subsequent edits require earlier/current field choices and another compatibility check. Move-assistant choices take priority over earlier move-field choices and are disclosed in the review. Exported Pokémon files alone cannot restore these records.

Suggestions use the installed PKHeX engine offline, with exact-game species/form and level data, including Gen I starting moves. Candidates are ordinary level-up/starting, form-specific, machine or tutor moves. Ranking prefers a small set of similar roles, then matching type and straightforward acquisition; unclassified roles receive no role bonus. Breeding, earlier-evolution and generated encounter possibilities are history-dependent, not ordinary suggestions. Only a fully valid preserved record in the same exact game/context can establish a retained move's encounter context; that still does not prove legitimate acquisition. TM/HM/tutor access, story progress and individual evolution timing are not inferred.

## Limits

- Species and actual form identity must exist in the destination. Same numeric form indices with different meanings are blocked. Temporary/fused, Totem and other adapter-excluded forms remain unavailable. Gen III Deoxys party placement is blocked; PC storage is required.
- Unresolved move choices, unsupported items, Mail, seals, Eggs, encoding, protected slots and full storage block the operation. Moves/forms are never silently replaced.
- PKHeX 26.12.2 throws when enumerating Diamond/Pearl/Platinum special tutors. The adapter retains verified level-up/machine/other tutor results and labels affected unresolved learning history unavailable. It never substitutes HGSS's different tutor table. Special event databases and exceptional learning histories are not exhaustive; “no supported learning route” is scoped to the installed engine, not a claim about every historical distribution. No move database is downloaded.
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
7. In a disposable archive, preview a level-40 Gen VII Kadabra with Psyshock, Dazzling Gleam, Psychic and Recover entering Red. Expect the first two moves to need choices, with actual names and explanations. Select Psybeam and Reflect (or review suggestions). Expect Psychic/Recover to stay, no duplicate choices, and disabled confirmation until all conflicts and final consent are resolved. Change a choice: consent must clear. Cancel once and verify no transfer occurred.
8. Check the scrolling move review, keyboard Tab/arrow selection, focus retention, optional learning details and both themes. Transfer with consent, reopen the archive, inspect the named move history and export the destination working save. In the emulator, check all four moves and PP. Return the unchanged Pokémon to Gen VII and verify original moves/PP/PP Ups. Edit a move between hops and verify that earlier/current reconciliation is required. Return game pair, choices, expected/actual moves/PP, theme, keyboard/focus result and emulator result; these visual/emulator checks remain **requires manual verification**.

Return the game pair, source/target formats, theme, selected choices, expected/actual Pokémon details, original-save hash comparison and emulator/hardware load result. Report exact error text if a route is blocked. Do not claim hardware acceptance solely from successful import or compilation.

Implementation and schema details are in [the audited plan](UNIVERSAL_TRANSFER_PLAN.md) and [archive format](ARCHIVE_FORMAT.md).
