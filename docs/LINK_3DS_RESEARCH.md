# Dexarium Link: independent Nintendo 3DS homebrew research

**Goal:** smallest independent, read-only 3DS client using **devkitARM + libctru**; no Checkpoint/PKSM UI or implementation copied. **Status:** source-index audit of upstream `master`, not a compiled/hardware-tested implementation. **Evidence labels:** **Verified** = observed source or project documentation; **Partial** = source location established, implementation path not fully traced; **Proposal** = design recommendation, not an upstream capability claim.

## 1. Detection and title enumeration

| Area | Exact source | Finding |
|---|---|---|
| Checkpoint title model | [`3ds/source/title.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/title.cpp) | **Verified:** `Title::load()` initializes media (`MEDIATYPE_SD`), card type (`CARD_CTR`), title ID, product code, save/extdata paths and accessibility flags. Overload `Title::load(u64 id, u8* _productCode, bool accessibleSave, bool saveIsGBA, bool accessibleExtdata, ...)` stores probed metadata. |
| Checkpoint scanner | [`3ds/source/loader.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/loader.cpp), [`titleprobe.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/titleprobe.cpp) | **Partial:** current scanner/probe source locations verified; individual hardware service calls and cartridge hot-swap logic need pinned-source tracing. |
| PKSM scanner | [`3ds/source/titles/loader.cpp`](https://github.com/FlagBrew/PKSM/blob/master/3ds/source/titles/loader.cpp) | **Verified:** `TitleLoader::scanTitles()` calls `scanCard()`, `AM_GetTitleCount(MEDIATYPE_SD, &count)` and `AM_GetTitleList(NULL, MEDIATYPE_SD, count, p)`, then filters recognized title IDs. `TitleLoader::scanSaves()` searches `/3ds/Checkpoint/saves` and candidate `main` files. |
| DS retail identification | Same PKSM loader | **Verified:** `dsIds` includes `ADA`, `APA`, `CPU`, `IPK`, `IPG`, `IRB`, `IRA`, `IRE`, `IRD` for Diamond/Pearl/Platinum/HG/SS/BW/B2W2. **Partial:** direct DS cartridge save read method and required privileged service are not established by this mapping alone. |

**Hardware caveat:** AM title enumeration is not equivalent to opening every save. Cartridge media, SD titles, DS cards and GBA/GB/GBC Virtual Console have different access paths. A minimal client should report unsupported media rather than claiming a readable save.

## 2. Save reading, restoration and Virtual Console

- **Checkpoint source targets:** [`3ds/source/archive.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/archive.cpp), [`io.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/io.cpp), [`fsstream.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/fsstream.cpp), [`titleprobe.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/titleprobe.cpp). **Partial:** these are relevant save/archive paths, but exact `FSUSER_OpenArchive`, `FSUSER_OpenFile`, read/commit/restore invocation sequences were not fully inspected; do not treat them as verified API recipes.
- **PKSM source:** [`3ds/source/titles/loader.cpp`](https://github.com/FlagBrew/PKSM/blob/master/3ds/source/titles/loader.cpp) includes `GbaHeader` with `.SAV` marker, CMAC, content ID, save offset and size. Its comment explicitly warns that CMAC must be recalculated **on save**. **Verified structure**, not a validated VC writer. GB/GBC VC save access and DS cartridge SPI access require separate tracing.
- **Project capability:** [Checkpoint README](https://github.com/BernardoGiordano/Checkpoint) documents 3DS cartridge/digital, DS cartridge, DSiWare and GBA VC backup/restore. [PKSM README](https://github.com/FlagBrew/PKSM) documents cartridge/digital support. These product claims do **not** establish that a plain unprivileged `.3dsx` can access every medium.
- **Proposal:** read-only first version should **never call** archive write/delete/commit/restore APIs; it should only read known supported save files, verify size and stream a copy to the PC. Keep restoration entirely out of scope.

## 3. Networking and local discovery

- **Checkpoint paths:** [`3ds/source/server.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/server.cpp), [`transfer.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/transfer.cpp), [`ftpserver.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/ftpserver.cpp), [`3ds/source/transferjob.cpp`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/source/transferjob.cpp). **Partial:** server/transfer/FTP modules exist; precise socket entry points and discovery packets have not been traced.
- **Verified documented transport:** Checkpoint `chlink` uses HTTP/1.1, multipart upload, four-digit PIN, configurable default port **8000**, `GET /transfer/info` and `POST /transfer/upload`. [chlink README](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/README.md), [receiver](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/receive.go).
- **Proposal:** avoid implementing network discovery in v1. Show the 3DS's LAN IPv4 address and a pairing code; the desktop enters the address manually. Send only after user confirmation. Local UDP discovery/mDNS can be evaluated later. **No evidence was found that Checkpoint's chlink implements mDNS discovery.**

## 4. Toolchain and packaging

- **Verified:** [`devkitPro/3ds-examples/templates/application/Makefile`](https://github.com/devkitPro/3ds-examples/blob/master/templates/application/Makefile) requires `DEVKITARM`, includes `$(DEVKITARM)/3ds_rules`, uses ARM11 `-march=armv6k`, links `-lctru`, and exposes `APP_TITLE`, `APP_DESCRIPTION`, `APP_AUTHOR`, `ICON` and optional `ROMFS`. This is the preferred starting point for a clean-room `.3dsx`.
- **Verified:** [`Checkpoint/3ds/Makefile`](https://github.com/BernardoGiordano/Checkpoint/blob/master/3ds/Makefile) configures `.cia` metadata including `RSF_PATH`, `UNIQUE_ID`, `PRODUCT_CODE`, banner/icon assets and `makerom`-oriented packaging; dependencies include `citro2d`, `citro3d`, `curl`, `mbedtls`, `zlib`, `libctru`, and third-party FTP/picoc code. Those are **Checkpoint's dependencies**, not the minimum Dexarium dependencies.
- **Verified:** [`PKSM/3ds/Makefile`](https://github.com/FlagBrew/PKSM/blob/master/3ds/Makefile) similarly uses `3ds_rules`, extensive core/submodule assets, and separate debug/release build trees. [PKSM README](https://github.com/FlagBrew/PKSM) documents `.cia` for CFW Home Menu and `.3dsx` for Rosalina Homebrew Launcher.
- **Proposal:** ship `.3dsx` first; add `.cia` only after service-access testing and a unique application title ID, banner, icon, and permissions are reviewed. No official retail-hardware execution without suitable homebrew/CFW entry point is established.

## 5. Licensing and reusable components

- **Verified:** [Checkpoint license](https://github.com/BernardoGiordano/Checkpoint/blob/master/LICENSE) and [PKSM license](https://github.com/FlagBrew/PKSM/blob/master/LICENSE) are GPL-3.0. Their source files also include additional attribution/origin terms; review the exact headers before reuse.
- **Recommendation:** reuse **documented platform APIs and concepts**, not copied GPL code, graphics, UI, or proprietary artwork. For a separately licensed Dexarium client, implement independently against libctru/devkitPro documentation; review each dependency's actual license and any static-linking implications. GPL copying into a distributed client needs legal review.

## 6. Minimum independent read-only client

**Suggested first milestone (not implemented):**

1. Boot from a simple `.3dsx` using `libctru`; plain text console UI only.
2. Initialize needed system services; enumerate **installed 3DS SD titles** using the verified `AM_GetTitleCount` / `AM_GetTitleList` pattern and detect a present 3DS cartridge using independently verified libctru calls.
3. Restrict selection to a small allowlist of known Pokémon title IDs; display ID, media, game label and read-access status.
4. Prefer **already-existing Checkpoint backup files on SD** for the first working transfer, avoiding privileged live-save access. Only later add direct 3DS save-archive reads after hardware tests.
5. Show LAN IP and pairing code, connect to a desktop receiver and transmit metadata plus a bounded read-only file stream. Avoid auto-discovery and remote commands initially.
6. Never restore, delete, modify, or commit save data. Record byte count and hash on both ends; display clear errors and allow cancellation.

**Explicitly defer:** retail DS save extraction, VC GBA/GB/GBC save extraction, privileged save archives, live editing, `.cia`, automatic discovery, restore and Checkpoint UI parity.

## 7. Test fixtures and risks

| Fixture/test | Expected validation |
|---|---|
| 3DS with no game card | Enumeration succeeds; card absent is reported |
| SD digital Pokémon title | Correct title ID and media; no save write |
| 3DS retail Pokémon card | Presence and media detected, or explicit unsupported status |
| DS retail Pokémon card | Detection-only or unsupported, never guessed raw save access |
| GBA/GB/GBC VC title | Enumeration without treating VC container as a normal `main` |
| Existing Checkpoint `main` backup | Byte-exact read-only transfer, length/hash match |
| Wi-Fi disconnected / interrupted transfer | No corruption, partial payload discarded, retry available |
| Malformed/oversized filename or payload | Bounded allocation and safe path handling |

**Risks:** homebrew service permissions vary by launch method; save encryption/CMAC/secure-value handling differs by title; cartridge hot-swap and media transitions can invalidate handles; networking can fail on local isolation; copying private save metadata may expose trainer details. Never infer live-save compatibility from title enumeration alone.

## Audit limitations

Exact Checkpoint/PKSM low-level archive calls, DS SPI access, VC save read routines, network discovery details and service privilege requirements were **not completely verified** from the inspected pages. Source pages were viewed on moving `master` branches, not a single pinned commit. Before engineering, pin both upstream SHAs and inspect the full call graphs and dependency licenses. This document is an architectural research note, **not** a certified API specification.
