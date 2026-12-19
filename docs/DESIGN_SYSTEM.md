# Dexarium · Retro Archival Workstation

The interface treats the archive as the workspace, saves as records and species as index entries. A cartridge mark, an illustrated lakeside archive and a small grid of pixel symbols establish the visual identity. Text, data and native dialogs carry the work.

## Semantic colors

`UiTheme.cs` is the source of semantic colors. `Design.cs` maps legacy helpers to the same text, success, focus and action tokens. Theme selection remains outside the archive in `~/.dexarium/theme.txt`. Artwork, title identities and collection reward accents retain their visual identity; do not use those accents as generic status signals.

| Meaning | Night foreground / surface | Day foreground / surface |
|---|---|---|
| Completed, safe, successful | #9DD6AE / #20362B | #23613E / #E9F4EC |
| Warning or decision needing attention | #F3C66E / #3B301F | #875000 / #FFF2D9 |
| Error, blocked or destructive | #FFAAA1 / #402625 | #A02B24 / #FCEDEA |
| Information or preserved history | #A1C9EA / #1E3041 | #1F577A / #EAF3FA |
| Ordinary text | #F1EDDF / #23282A | #222826 / #FFFDF5 |
| Secondary text | #B2BBB7 | #525D59 |
| Control boundary | #667579 | #7D878B |
| Primary action label / fill | #12212D / #ADC6D9 | #FFFFFF / #293F4D |

`ReadableUi.Status` pairs every semantic color with a symbol, meaningful label and accessible name. Blue means remembered history, not a new inventory item. Amber recommendations say **Suggested · not selected**. A selected action still says **final approval needed**. Green **checks passed** does not mean the user has approved the transfer. A genuine blocker takes red priority even while the independent remaining-decision count is nonzero. Neutral actions such as Next do not use destructive red.

Automated relative-luminance tests check semantic text on its own surface, ordinary surface and ground at ≥4.5:1; primary labels and secondary text also meet ≥4.5:1 in the tested pairs. Focus colors and control boundaries meet ≥3:1 against ground/surface. Semantic foreground/surface contrasts range from 5.97:1 to 8.05:1. These are token-pair measurements, not certification of native rendering, disabled controls, OS high-contrast modes or assistive-technology behavior.

## Type and layout

- Use `ReadableUi.BodyFont` for body copy and controls: platform sans-serif fallbacks (Segoe UI, Helvetica Neue, Noto Sans, DejaVu Sans). Body text is normally 16, supporting text 14–15, and meaningful headings 18–24. Paragraphs use 1.45 line spacing and wrap; shared detail text is capped at 660 logical pixels. Bold labels and short important values, not long passages. Jersey 10 is reserved for branding and short decorative headings; its [license](../notices/Jersey10-OFL.txt) ships with the app. Technical identifiers can use the existing monospace helper inside advanced views.
- Space from a four-point base. Use 4 for closely related lines, 8 within controls, 12–16 between controls and 24–32 for larger separations. One-point rules and three-point corners preserve the grid. Selection has a leading bar. Keyboard focus adds a contrasting outline.
- Native macOS chrome remains intact. The 208-point rail contracts to 168 below 1020. At compact width, recovery and activity move below the library, the original-status column becomes a summary, and slot grids use four columns instead of six. Minimum client size is 800 × 560.
- The shell owns native dialogs and focus. Workspace owns selected save, cached reports, recent session activity and recovery file counts. It never adds presentation state to portable records. The [audit](UI_AUDIT.md) links the visual and platform references.

## Components

| Source | Pattern and contract |
|---|---|
| UiTheme.cs / ReadableUi.cs | Semantic tokens, legible text, labeled status notices, grouped cards, individual before/after rows and lazy expandable sections |
| DetailLayouts.cs / TransferDetails.cs | Per-field group, source value, destination value, reason and preservation state; technical values remain optional |
| Design.cs | Shared typography, palette mapping, sections, buttons, visible focus and ten-cell pixel glyphs |
| Shell.cs | Native window, theme preference, shortcuts, drop handling, bitmap cache and SpriteCatalog access |
| Navigation.cs | Sidebar, contextual toolbar, empty state, overview, activity and settings |
| Landscape.cs | Original panoramic illustration with integer-aligned steps, anchored to the right edge |
| LibraryView.cs | Reusable search field, list/grid comparison, trainer profile, slot grid and expandable PC sections |
| Pokedex.cs | National number search, keyboard-selectable list, source picker and scrollable specimen inspector |

The sprite service is the sole source for creature images. See [artwork and rendering](SPRITE_ASSETS.md). Keep pixel edges on artwork and ordinary text rendering on labels. Always pair color with text, a marker or a symbol.

## Task 004 · original Bank design proposal

Reuse the slot grid and specimen inspector. Address cells by stable identity plus visible box and position. Keep focus distinct from selection. Use a leading accent and a checked marker for a selected slot, Shift for a contiguous range and Command for independent selection. Show the count and shared attributes in a multi-selection inspector. Provide a keyboard action equivalent to drag-and-drop, a destination outline, an explicit rejection reason, a before/after preview and Escape cancellation. The current analyzer presents read-only occupied slots. It exposes no Bank actions, multi-selection or drop targets for moving Pokémon.

## Task 006 · implemented interaction

See [Bank screenshots and keyboard controls](POKEMON_BANK.md). The multi-selection inspector displays the latest selected record and the batch count. The Move dialog provides a keyboard alternative to dropping onto slots or box tabs.

## Contextual help

Use the shared glossary for game terms and archive concepts. Add a `HelpTopic` and its title and definition in `src/Dexarium.Presentation/Glossary.cs`. Keep the explanation short and describe what the term means for the player. Reuse the same topic everywhere the meaning is the same.

In a Shell view, use `Explain(Txt("Living Dex"), HelpTopic.LivingDex)` beside a label. For a control that must stretch, reserve a 24 px column for `Info(HelpTopic.Working)`. Place help alongside a heading or summary rather than inside another button or every repeated row. Keep ordinary data previews such as a full filename separate.

`ContextHelp.cs` uses the active palette, a focus ring, an accessible name and screen-reader help text. Check hover, Tab focus, click, Enter or Space, Escape and focus loss in both themes. Verify the explanation wraps and narrow windows keep the adjacent label readable.

Use **Seen** for encounters and **Caught** for a game's recorded captures. **Registered** aggregates caught flags across active saves. **Collected** describes current holdings in the selected scope. A Living Dex star depends on currently held forms, even when the registration remains after a transfer.

## Detail layouts and acceptance

Use `ReadableUi.Comparison` for individual changes, with original/before and destination/after values on separate wrapped rows. Supply a short reason and a concise preservation state; explain the archive dependency once at the section level. Use `ChangeGroups` for Universal fields, with separate natural-stat, training, move, Trainer and history groups. Unknown/internal identifiers remain individually readable in Advanced details. Do not join a dozen field names into a single line. `ReadableUi.Fold` builds its content on first expansion, avoiding work for long hidden reports.

The wizard retains all three steps and existing consent/transaction behavior. Preparation uses amber decision cards and blue selected-but-unapproved states; review uses structured comparisons and a blue preservation notice. Full diagnostic messages, engine notes, learning candidates and exact internal values remain in separate advanced sections. The same primitives apply to Inspector conversion history, editor and repair previews, legality details and Devices status. No Pokémon or archive policy is changed by these controls.

Automated evidence includes control-tree checks for wrapping, line spacing, width caps, separate values/reasons, lazy expansion, text/icon status labels, navigation and consent. Native font measurement and visual acceptance remain **requires manual verification**. In the packaged app, use both themes and a disposable archive; inspect every wizard step at about 400×360 and normal size, expand each detail group, and verify long values wrap with the footer still accessible. Test Tab/Shift+Tab, arrows, Space, Escape and focus outlines. Check Inspector history, a discarded editor/repair preview, legality notes and Devices status; verify green/amber/red/blue labels match their meaning. Test VoiceOver/screen-reader announcements and OS high contrast/text scaling separately. Return screenshots of any clipping or unclear state, including theme, window size, step/screen and expected/actual behavior.
