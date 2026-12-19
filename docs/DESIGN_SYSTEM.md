# Dexarium · Retro Archival Workstation

The interface treats the archive as the workspace, saves as records and species as index entries. A cartridge mark, an illustrated lakeside archive and a small grid of pixel symbols establish the visual identity. Text, data and native dialogs carry the work.

## Semantic colors

The Palette record in src/Dexarium.App/Design.cs supplies these tokens. Theme selection is stored in ~/.dexarium/theme.txt outside the archive. Night is the default. Only the original landscape and cartridge illustrations have intrinsic colors.

| Role | Night | Day |
|---|---|---|
| Ground | #171A1C | #F6F3EA |
| Navigation rail | #1D2123 | #E9E6DC |
| Surface | #23282A | #FFFDF5 |
| Separator | #393F40 | #CBC9BE |
| Text | #F1EDDF | #222826 |
| Secondary text | #B2BBB7 | #525D59 |
| Accent | #F38B70 | #9D3929 |
| Verified | #91C4AC | #27634D |
| Selection | #42302B | #F2D9CB |
| Primary action | #AC4431 | #A93F2D |
| On primary | #FFF9EC | #FFFFFF |
| Focus | #FFD28D | #93412B |

Measured WCAG relative luminance contrast for night/day pairs is 14.92/13.52 for text on ground, 7.59/6.72 for secondary on surface, 5.17/5.10 for accent on selection, 6.33/5.23 for verified on selection and 5.52/6.11 for primary button labels. These checks cover the listed pairs only. Verify native focus, hover, high contrast and accessibility tools separately.

## Type and layout

- Use the Avalonia platform default for body and control text at 14, supporting text at 13, section headings at 17 and page headings at 22–28. Technical values use Menlo with platform fallbacks. Silkscreen is limited to the wordmark and short captions. Its [license](../notices/Silkscreen-OFL.txt) ships with the app.
- Space from a four-point base. Use 4 for closely related lines, 8 within controls, 12–16 between controls and 24–32 for larger separations. One-point rules and three-point corners preserve the grid. Selection has a leading bar. Keyboard focus adds a contrasting outline.
- Native macOS chrome remains intact. The 208-point rail contracts to 168 below 1020. At compact width, recovery and activity move below the library, the original-status column becomes a summary, and slot grids use four columns instead of six. Minimum client size is 800 × 560.
- The shell owns native dialogs and focus. Workspace owns selected save, cached reports, recent session activity and recovery file counts. It never adds presentation state to portable records. The [audit](UI_AUDIT.md) links the visual and platform references.

## Components

| Source | Pattern and contract |
|---|---|
| Design.cs | Palette, type helpers, grid columns, section titles, label/value rows, buttons, status indicator and ten-cell pixel glyphs |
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
