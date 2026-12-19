# Dexarium UI audit · before Task 004

Captured the original Avalonia client area on macOS arm64 with two synthetic saves. These PNGs render the actual control tree, excluding native title chrome. Saves and the analyzer shared a single page. The harness cleared the selection for the library capture, then selected Red for the analysis capture. The sidebar and title are identical in both states.

| View | 1200 × 800 | 840 × 640 | Observations |
|---|---|---|---|
| Dashboard | [Wide](ui/before/dashboard-1200.png) | [Compact](ui/before/dashboard-840.png) | A full-width count panel, drop hint and two small buttons occupy the upper portion. There is no collection breakdown, recovery status or operation history. |
| Saves | [Wide](ui/before/saves-1200.png) | [Compact](ui/before/saves-840.png) | Filename, game and trainer share a single button label. Comparing play time and dex requires selecting each save. |
| Analyzer | [Wide](ui/before/analyzer-1200.png) | [Compact](ui/before/analyzer-840.png) | Import and a long hash appear before the party. At 840 × 640 even the first party member is below the fold. Metrics are concatenated strings in a second rounded panel. |
| Pokedex | [Wide](ui/before/pokedex-1200.png) | [Compact](ui/before/pokedex-840.png) | Every species repeats the same rounded panel and fallback. Nine tiles are visible or partially visible at compact size. There is no species search or persistent detail view. |
| Settings | [Wide](ui/before/settings-1200.png) | [Compact](ui/before/settings-840.png) | Appearance is descriptive text. The two cards repeat the dashboard treatment and there is no theme control. |
| Welcome | [Wide](ui/before/welcome-1200.png) | [Compact](ui/before/welcome-840.png) | Archive commands appear both in navigation and in a wide panel. The small sprite is the only illustration. |

![Original analyzer](ui/before/analyzer-840.png)

## Implementation findings

Shell.cs constructs every page in Draw. The sidebar, body and tile helpers share fixed colors and use corner radii of 8 and 14, gaps of 8 and 10, and padding of 14, 18 and 26. Mint identifies active navigation, primary actions and plain metadata. Native file dialogs, shortcuts, duplicate consent, checksum checks and nearest-neighbor sprite rendering are worth retaining. Replace the panel-per-section pattern with page-specific tables, inspectors and separators. Use one visual vocabulary for identity, selection, focus and status.

## Research applied

- [NN/g visual principles](https://www.nngroup.com/articles/principles-visual-design/) and [visual design examples](https://www.nngroup.com/articles/good-visual-design/) inform contrast, a small type hierarchy and grouping through proximity.
- [Apple HIG](https://developer.apple.com/design/human-interface-guidelines/), [sidebars](https://developer.apple.com/design/human-interface-guidelines/sidebars) and [toolbars](https://developer.apple.com/design/human-interface-guidelines/toolbars) inform compact navigation, grouped commands, native dialogs and window chrome.
- [Carbon](https://www.carbondesignsystem.com/) and its [spacing guidance](https://carbondesignsystem.com/elements/spacing/overview/) inform reusable tokens and consistent local spacing.
- [Avalonia interpolation](https://docs.avaloniaui.net/docs/graphics-animation/image-interpolation) informs unsmoothed sprite sampling and aliased pixel shapes. Keep ordinary type antialiased.
