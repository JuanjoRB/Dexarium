# Dexarium · third-party notices

Dexarium is GPL-3.0-or-later. See LICENSE. The linked application must ship with corresponding source, notices and modification history as described in docs/LICENSING.md. Assets are separately documented in docs/SPRITE_ASSETS.md. No upstream artwork is included as a sprite pack.

This net10.0 inventory includes build and test dependencies. It comes from a scratch NuGet restore and each package's nuspec. ANGLE supplies a BSD-style LICENSE file. The legacy xunit.abstractions license URL refers to the [xUnit project license](https://github.com/xunit/xunit/blob/main/LICENSE). Retain upstream license texts, attributions and native component notices with any binary distribution.

```
Avalonia/11.3.23 MIT
Avalonia.Angle.Windows.Natives/2.1.25547.20250602 BSD-3-Clause (package LICENSE)
Avalonia.BuildServices/11.3.2 MIT
Avalonia.Desktop/11.3.23 MIT
Avalonia.FreeDesktop/11.3.23 MIT
Avalonia.Native/11.3.23 MIT
Avalonia.Remote.Protocol/11.3.23 MIT
Avalonia.Skia/11.3.23 MIT
Avalonia.Themes.Fluent/11.3.23 MIT
Avalonia.Win32/11.3.23 MIT
Avalonia.X11/11.3.23 MIT
HarfBuzzSharp/8.3.1.1 MIT
HarfBuzzSharp.NativeAssets.Linux/8.3.1.1 MIT
HarfBuzzSharp.NativeAssets.macOS/8.3.1.1 MIT
HarfBuzzSharp.NativeAssets.WebAssembly/8.3.1.1 MIT
HarfBuzzSharp.NativeAssets.Win32/8.3.1.1 MIT
MicroCom.Runtime/0.11.0 MIT
Microsoft.CodeCoverage/18.0.1 MIT
Microsoft.Data.Sqlite/10.0.11 MIT
Microsoft.Data.Sqlite.Core/10.0.11 MIT
Microsoft.NET.Test.Sdk/18.0.1 MIT
Microsoft.TestPlatform.ObjectModel/18.0.1 MIT
Microsoft.TestPlatform.TestHost/18.0.1 MIT
Newtonsoft.Json/13.0.3 MIT
PKHeX.Core/26.12.2 GPL-3.0-or-later
SkiaSharp/2.88.9 MIT
SkiaSharp.NativeAssets.Linux/2.88.9 MIT
SkiaSharp.NativeAssets.macOS/2.88.9 MIT
SkiaSharp.NativeAssets.WebAssembly/2.88.9 MIT
SkiaSharp.NativeAssets.Win32/2.88.9 MIT
SQLitePCLRaw.bundle_e_sqlite3/2.1.12 Apache-2.0
SQLitePCLRaw.core/2.1.12 Apache-2.0
SQLitePCLRaw.lib.e_sqlite3/2.1.12 Apache-2.0
SQLitePCLRaw.provider.e_sqlite3/2.1.12 Apache-2.0
Tmds.DBus.Protocol/0.21.3 MIT
xunit/2.9.3 Apache-2.0
xunit.abstractions/2.0.3 Apache-2.0 (xUnit)
xunit.analyzers/1.18.0 Apache-2.0
xunit.assert/2.9.3 Apache-2.0
xunit.core/2.9.3 Apache-2.0
xunit.extensibility.core/2.9.3 Apache-2.0
xunit.extensibility.execution/2.9.3 Apache-2.0
xunit.runner.visualstudio/3.1.5 Apache-2.0
```

## macOS build

The self-contained Apple Silicon build includes Microsoft.NETCore.App.Runtime.osx-arm64 10.0.16 (MIT). The SDK probe also retrieved the MIT ASP.NET runtime pack, which is not an app dependency. The notices folder contains runtime, rendering and other license texts. The MIT grant in notices/MIT.txt applies with each package's respective copyright.

- Avalonia · Copyright 2013–2026 © The AvaloniaUI Project
- MicroCom · Copyright 2021 © Nikita Tsukanov
- Tmds.DBus · Tom Deseyn
- Microsoft.Data.Sqlite and .NET · .NET Foundation and Contributors
- SQLitePCLRaw · Copyright 2014–2024 SourceGear, LLC. Apache-2.0. SQLite engine is public domain.
- PKHeX.Core · kwsch and contributors. GPL-3.0-or-later. Package reference only, no source modifications. See LICENSE and docs/LICENSING.md.

This local build is for testing. Before publishing any binary, supply the exact corresponding sources and build scripts with the release and check all bundled native notices.

## Interface typography

Jersey 10 Regular · Copyright 2023 The Soft Type Project Authors (https://github.com/scfried/soft-type-jersey). Unmodified font from [Google Fonts](https://github.com/google/fonts/tree/main/ofl/jersey10), distributed under the [SIL Open Font License 1.1](notices/Jersey10-OFL.txt).

Silkscreen Regular · Copyright 2001 The Silkscreen Project Authors (https://github.com/googlefonts/silkscreen). Unmodified font from [Google Fonts](https://github.com/google/fonts/tree/main/ofl/silkscreen), distributed under the [SIL Open Font License 1.1](notices/Silkscreen-OFL.txt). The desktop bundle includes this notice and license.

### Legality report design

[PKMDS-Blazor](https://github.com/codemonkey85/PKMDS-Blazor) by codemonkey85 and contributors (GPL-3.0) informed the report fields and status names through [LegalityReportEntry](https://github.com/codemonkey85/PKMDS-Blazor/blob/main/Pkmds.Rcl/LegalityReportEntry.cs) and [LegalityStatus](https://github.com/codemonkey85/PKMDS-Blazor/blob/main/Pkmds.Rcl/LegalityStatus.cs). Dexarium independently implements these models and adds an unavailable state. No PKMDS assets are distributed. PKHeX.Core performs all legality checks.

### Individual legality fixes · 2026-12-14

Adapted from [PKMDS-Blazor services at 3fa4332](https://github.com/codemonkey85/PKMDS-Blazor/tree/3fa4332675002db0cbd91a030279c6add49ed038/Pkmds.Rcl/Services), copyright codemonkey85 and contributors, GPL-3.0. See [LICENSE](LICENSE). Dexarium uses GPLv3 for these adaptations. Preserve this attribution and provide corresponding source with distributions.

Dexarium adapted the move and met suggestion logic from LegalityFixService and the encounter search pattern from LegalizationService in Dexarium.Engine/Repairs.cs. Changes include clone-only previews, international Game Boy layouts, bounded same-species rebuilds and rechecking serialized results. ILegalityFixService, ILegalizationService, LegalityHelpers, PkmDiffer and FixOutcome informed the interfaces, status handling and field comparison. Dexarium implements its own Game Boy comparison and append-only acceptance workflow.
