# Task 004 · visual review

[Audit and design research](UI_AUDIT.md) · [Design system](DESIGN_SYSTEM.md) · [Asset permissions](SPRITE_ASSETS.md)

## Gallery

Actual Avalonia client areas rendered on an Apple Silicon Mac. Wide is 1200 × 800 and compact is 840 × 640. Captures exclude OS chrome. Both games are synthetic fixtures, with one party member each. The matching fallback symbols are intentional where a permitted sprite pack is absent.

| Screen | Before | Night | Day |
|---|---|---|---|
| Dashboard | [Wide](ui/before/dashboard-1200.png) · [Compact](ui/before/dashboard-840.png) | [Wide](ui/after/dashboard-1200.png) · [Compact](ui/after/dashboard-840.png) | [Wide](ui/light/dashboard-1200.png) · [Compact](ui/light/dashboard-840.png) |
| Saves | [Wide](ui/before/saves-1200.png) · [Compact](ui/before/saves-840.png) | [Wide](ui/after/saves-1200.png) · [Compact](ui/after/saves-840.png) | [Wide](ui/light/saves-1200.png) · [Compact](ui/light/saves-840.png) |
| Analyzer | [Wide](ui/before/analyzer-1200.png) · [Compact](ui/before/analyzer-840.png) | [Wide](ui/after/analyzer-1200.png) · [Compact](ui/after/analyzer-840.png) | [Wide](ui/light/analyzer-1200.png) · [Compact](ui/light/analyzer-840.png) |
| Pokédex | [Wide](ui/before/pokedex-1200.png) · [Compact](ui/before/pokedex-840.png) | [Wide](ui/after/pokedex-1200.png) · [Compact](ui/after/pokedex-840.png) | [Wide](ui/light/pokedex-1200.png) · [Compact](ui/light/pokedex-840.png) |
| Settings | [Wide](ui/before/settings-1200.png) · [Compact](ui/before/settings-840.png) | [Wide](ui/after/settings-1200.png) · [Compact](ui/after/settings-840.png) | [Wide](ui/light/settings-1200.png) · [Compact](ui/light/settings-840.png) |
| Welcome | [Wide](ui/before/welcome-1200.png) · [Compact](ui/before/welcome-840.png) | [Wide](ui/after/welcome-1200.png) · [Compact](ui/after/welcome-840.png) | [Wide](ui/light/welcome-1200.png) · [Compact](ui/light/welcome-840.png) |
| Grid | Unavailable | [Wide](ui/after/grid-1200.png) · [Compact](ui/after/grid-840.png) | [Wide](ui/light/grid-1200.png) · [Compact](ui/light/grid-840.png) |

![Archive overview](ui/after/dashboard-1200.png)

## Findings and changes

- **Dashboard.** The archive name and landscape lead into a single horizontal summary. Counts reflect party and PC entries across imported records. Distinct species are deduplicated by species ID. Shiny DVs reflect the existing analyzer flag. Save rows open the inspector. Recent activity is session-only. Recovery counts matching local sibling filenames, without verifying those backups. The inventory check refers to the last verified archive load.
- **Saves.** Search by filename, alias, game or trainer. Compare play time, dex counts and badges in the table or compact grid. Original verification remains visible at both widths. The import flow retains the duplicate link/skip choice.
- **Analyzer.** The toolbar holds the return and export actions. Trainer, badge count, dex and party precede PC boxes. Expand boxes to review occupants. Progress, raw event flags, manual title, filename associations and checksum remain available below. The first pass placed the scrollbar over the right edge of the status. A dedicated inset separates it from text.
- **Pokédex.** Choose a source save and filter by national number, species or state. The list and inspector scroll independently. The first pass used a blue native selection and placed a sprite over the illustrated tower. The final selection uses a narrow marker and the inspector uses a separate specimen field. Species keys remain independent of source-save generation.
- **Settings and welcome.** Switch themes locally and inspect sprite status, preservation behavior and shortcuts. With no archive open, the start screen offers create and open actions. No future module controls are exposed.

![Save comparison](ui/after/saves-1200.png)
![Save analyzer](ui/after/analyzer-1200.png)
![Pokédex in day mode](ui/light/pokedex-840.png)

## Verification

| Check | Result |
|---|---|
| Visual review | Reviewed original and redesigned controls using the same synthetic archive, including wide and compact states. Checked both themes and the alternate grid. |
| Keyboard and search | Passed routed Command+3, Command+F, focus, filter 025 returning one entry, and Command+2 in the native capture harness. |
| Build and packaging | Solution built with zero errors and warnings. Verified the ad hoc signature of the arm64 macOS bundle and launched its smoke check. |
| Existing tests | All 28 xUnit tests passed. No test was removed. |
| Pixel check | Native 3× rendering check passed for exact pixel blocks and transparency. |
| Pending manual QA | VoiceOver, full keyboard traversal, physical drag/drop and file dialogs, additional display scale factors and third-party sprite packs. |

No Domain, engine, save parser, archive, completion model or trading behavior changed. The new Finder icon and Silkscreen license are packaged alongside the desktop app.
