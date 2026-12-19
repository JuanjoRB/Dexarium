# Licensing and distribution decision

**GPL-3.0-or-later selected.** Dependency verification and runtime details appear below. This is an engineering compliance plan. Obtain legal review before selecting distribution terms. See [source revisions](REPOSITORY_AUDIT.md).

| Component | Evidence and implications |
|---|---|
| [PKHeX.Core project](https://github.com/kwsch/PKHeX/blob/95a9d43196354e62679eab04b0ae37ea67dfb9be/PKHeX.Core/PKHeX.Core.csproj) | Package declares GPL-3.0-or-later and requires acceptance. Root LICENSE contains GPLv3. Plan for the linked desktop application to be distributed under GPLv3-compatible terms satisfying the GPL for the whole combined work. An adapter does not remove these obligations. |
| [PKVault](https://github.com/Chnapy/PKVault/blob/a11c475487599cce1fce52a30f65f0b93702003d/LICENSE) | GPLv3, no blanket later-version permission assumed. Explicit Pokémon Company image notice. README identifies Pixel Operator under CC BY 4.0 and Kenney prompts under CC0. Avoid copying frontend, DLL, migrations, data and artwork. Independently design behavior from requirements. |
| [PKSM Bank.cpp](https://github.com/FlagBrew/PKSM/blob/9cad15694c1e90cc058ddd285eb68d56c7ad9ac8/3ds/source/Bank.cpp) and [Core Sav1.cpp](https://github.com/FlagBrew/PKSM-Core/blob/d9bca6fcdf622760a0aa963565b102276e2ae2a3/source/sav/Sav1.cpp) | Both repositories include GPLv3. Sampled headers grant v3 or later with section 7(b)/(c) attribution and origin requirements. Preserve required notices, identify modified material and avoid misrepresentation. Review each file and submodule separately before reuse. Reference only. |

## Linked-release checklist

Apply [GPLv3 sections 1–7 and 10](https://choosealicense.com/licenses/gpl-v3/) to the actual distribution. Private evaluation and conveying binaries have different obligations.

1. Approve a GPLv3 release model before linking. If incompatible with product goals, defer integration and evaluate independently licensed alternatives or obtain separate permission. Process separation alone offers no automatic exemption.
2. Keep copyright, license, warranty and attribution notices. Include license texts, prominent dated change notices and applicable interactive legal notices.
3. For downloadable releases provide equivalent access to exact Corresponding Source alongside binaries, including modifications, required scripts and build/install instructions. Archive each release’s source and dependency revisions. Review Installation Information obligations where applicable and any storefront, signing or DRM restrictions. Impose no additional restrictions on GPL rights.
4. Generate a per-platform dependency inventory from locked packages and published contents. Verify licenses, source offers and notice files for runtime, Avalonia rendering/native assets, SQLite provider and bundled binaries. Expected starting points are MIT for core .NET/Avalonia and public-domain SQLite engine. Verify actual versions and exceptions. Keep xUnit and test runners development-only. No resolved dependency graph or final clearance exists yet.
5. Review embedded game tables, strings and asset rights independently. PKHeX README credits MIT QRCoder and pokesprite. Check actual shipped contents before including notices. Exclude unapproved sprites, logos, ROMs, fonts and copyrighted artwork. Review product naming for trademark risk.
6. Track provenance, consent, redistribution scope and hashes for each fixture. Public repository visibility alone does not establish permission. Never bundle personal saves, trainer data or unreviewed third-party samples.

## Task 002 approval

Dexarium adopts GPL-3.0-or-later for the combined work. The restored PKHeX.Core 26.12.2 nuspec specifies GPL-3.0-or-later, no package dependencies, repository commit 261203031810. The separate probe inventory is in [third-party notices](../THIRD_PARTY_NOTICES.md). Apply the above checklist before distributing binaries, including native Skia, HarfBuzz, SQLite and runtime notices. The locally built application includes the .NET runtime. See the inventory for native notices.
