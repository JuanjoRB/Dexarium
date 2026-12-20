# Dexarium Link GPU interface

## Renderer audit and minimal proposal

The previous renderer writes individual RGB565 pixels into rotated LCD buffers for every rectangle, font glyph and cover. Jersey 10 comes from displayfont.h. The cover source contains 23 raster images of 116 × 116, totaling 618,976 bytes. Drawing, input dispatch and screen state share main.c. The camera worker supplies preview snapshots to drawCamera. Networking opens the software keyboard and performs its own pairing and transfer flow.

The renderer uses explicit RGB565 LCD initialization and explicit RGBA8-to-RGB565 display transfers for both targets. libctru consoleInit configures RGB565 screens, while C2D_CreateScreenTarget defaults to RGB8 output. That former mismatch caused repeated bands and incorrect colors on hardware. render_format.h now defines the shared format and transfer flags, with compile-time checks and runtime LCD-format guards.

The renderer in ui_gpu.c provides shared theme colors, system-font labels, system-font headings, game tiles, selection borders, status banners and button hints. It draws both screens for Games, Connect, Send and About, and renders completed camera snapshots through the same GPU theme. The bottom-screen hit rectangles and existing A/B, Left/Right, L, R, SELECT and START actions remain the input contract. All sections share the same system font, palette, header, buttons and footer. Camera capture and networking logic remain in their existing modules. The prior CPU renderer is retained for allocation failure. Each GPU frame completes before control returns to the input loop or scanner. Shutdown performs queue cleanup without C3D_FrameSync, because HOME suspension disables its VBlank callbacks. The main lifecycle hook cancels capture and established connections before suspension. Allocation failure returns to the CPU browser.

No Checkpoint or Homebrew Launcher source or artwork was copied for this UI pass. The original Dexarium mark and existing game covers are reused. Existing Jersey data remains in the CPU screens. The GPU browser uses system-font headings following hardware reports of broken custom-atlas glyphs.

## Architecture references inspected

- Installed devkitPro examples at graphics/gpu/gpusprites and graphics/printing/system-font demonstrate screen targets, frame submission, sprite images and bounded dynamic text buffers. citro2d 1.7.0 and citro3d 1.7.1 are installed. System-font headings and labels use C2D_TextParse, measurement and proportional fitting.
- Homebrew Launcher revision 5a0110a6e8f790c1b6a621e91ed6c733ebfcefd7 separates drawing targets/frame submission from menu and title-selection state. [drawing.c](https://github.com/devkitPro/3ds-hbmenu/blob/5a0110a6e8f790c1b6a621e91ed6c733ebfcefd7/source/drawing.c), [source/ui](https://github.com/devkitPro/3ds-hbmenu/tree/5a0110a6e8f790c1b6a621e91ed6c733ebfcefd7/source/ui).
- Checkpoint revision 740f221a853db784401458fe74276977afcfa8b0 supplies the inspected gui.cpp and clickable.cpp architecture. Scrollable was inspected at the historical v3.7.4 revision 0f6ce0d8f76ee0e14c421455e239f78f6eef2aed. The requested messagebox.cpp filename is absent from these trees. The available MessageOverlay.cpp was inspected for modal/message layout separation. [gui.cpp](https://github.com/BernardoGiordano/Checkpoint/blob/740f221a853db784401458fe74276977afcfa8b0/3ds/source/gui.cpp), [clickable.cpp](https://github.com/BernardoGiordano/Checkpoint/blob/740f221a853db784401458fe74276977afcfa8b0/3ds/source/clickable.cpp), [scrollable.cpp](https://github.com/BernardoGiordano/Checkpoint/blob/0f6ce0d8f76ee0e14c421455e239f78f6eef2aed/3ds/source/scrollable.cpp), [MessageOverlay.cpp](https://github.com/BernardoGiordano/Checkpoint/blob/740f221a853db784401458fe74276977afcfa8b0/3ds/source/MessageOverlay.cpp).

## Texture and memory verification

The cover source is RGB565. The black-cover defect came from the earlier source converter treating a top-down BMP's negative height as an empty row range. All 23 cover images have been regenerated from the existing local PNGs with signed-height handling and validation for 24-bit RGB and 32-bit masked RGB. Blank artwork is rejected during conversion and packaging.

At build time pack_covers.py creates tex3ds RGBA8 sprite sheets. At runtime citro2d imports and draws their own subtexture metadata. Only three visible sheets are resident, totaling 196,608 bytes for 128 × 128 RGBA8 textures. The selected icon uses another 16,384-byte texture, for 208 KiB of application textures before camera scanning. The camera allocates one additional 512 × 256 RGBA8 preview texture lazily, adding 512 KiB. Total application textures after scanning are 720 KiB, all released at shutdown. There is an 8 KiB CPU icon buffer and the existing render targets, text buffer and command queue. Both package sizes grow because they retain the source covers and the generated sheets. Hardware memory headroom remains unmeasured.

The native game-icon read uses the same metadata source as Checkpoint's smdh.cpp and iconstore.cpp. CTR titles supply the 48px tiled RGB565 largeIcon at SMDH offset 0x24C0. DS cards supply the indexed legacy banner icon and BGR555 palette. The icon's CPU color conversion is validated independently. Texture rows follow the tex3ds convention without the earlier extra inversion. This implementation does not copy Checkpoint source or artwork.

Public builds now generate 23 original numbered cartridge placeholders and embed `build/covers.rgb565`. The previous private source hash was E569A6FC647A6E7521812012A3C086065F8A4E4894F60A9C5B2DEBCD2D4AA688. To regenerate authorized local RGB565 pixels, run convert_covers.py with the 3DS PNG directory and the project img directory, then opt in with `make COVER_SOURCE=covers.rgb565`. Plain `make` restores the public placeholders. See README.md for exact commands. No cover artwork downloads automatically. GPU dimensions, index order and runtime memory budgets are unchanged.

Both CPU and GPU headers display version 0.16.3, title count and console-local HH:MM, refreshed each minute. CIA title version is 259, the corresponding packed version. L selects the previous tab and R the next, wrapping at either end. X rescans only on Games.

## Verification status

Public-cover build qualification (2026-12-18): **Passed** an isolated public-source build with no `img/`, local RGB565 source or initial build directory. Both `.3dsx` and `.cia` compiled using GNU Make 3.81 and the installed devkitPro toolchain; the downloaded Mbed TLS archive passed the pinned hash check. **Passed** cover build-graph/source-switch tests, all 23 RGB565 round-trips, tex3ds pixel-layout checks, BMP converter fixtures and GPU-sheet bounds/UV checks. The generated RGB565 source is 618,976 bytes and GPU blob is 1,507,877 bytes. Verified both blobs are embedded in the ELF and an unchanged build schedules no conversion, compile or packaging. Compiler warnings remain in the existing quirc code. **Requires hardware verification:** placeholder rendering, title selection, QR pairing and a save transfer using the public packages. No runtime acceptance is claimed by compilation.

Passed compilation and packaging for .3dsx and .cia after correcting the LCD transfer format. The compiled ARM code was inspected and both target output calls use 0x2000 (RGB565), with both LCD guards checking RGB565. The default RGB8 screen-target helper is absent from the linked executable. Passed 23-cover tiling round-trip, tex3ds reference conversion and existing camera host checks in the preceding renderer pass. The current update passed shoulder-tab/header checks, top-down and bottom-up BMP fixture checks, all 23 sprite-sheet metadata and full-color source-pixel checks, retained tex3ds reference checks, SMDH/DS icon decoding and both package builds. Hardware testing found the earlier RGB8/RGB565 transfer mismatch. The corrected output format still requires hardware confirmation of rendering, color fidelity, frame synchronization and memory headroom. No automated screenshot campaign was run.

Run the focused texture check from clients/3ds with tex3ds on PATH.

```sh
make test-texture
```

## Hardware acceptance

1. Launch the updated 3DSX, then test the CIA separately. Expect the Games screen to show the original archive mark and readable headings, one full-size selected cover with teal selection border, and smaller neighboring covers. The former red underline is removed. Check the native title icon beside the selected game name.
2. Browse every detected title with Left/Right and touch Previous/Next. Check covers are upright, colors match the original artwork, selection order wraps correctly and repeated browsing does not produce flicker or scrambled textures.
3. Use L and R to visit Connect and Send, then return to Games. Repeat with SELECT About and B. Expect clean screen transitions, readable labels and the same input actions.
4. Pair once by manual code and once by camera. Cancel a camera attempt with B, reopen it, then complete pairing. Expect the existing live preview and pairing behavior.
5. Send a disposable save copy and review it on Desktop. Expect the existing verified receipt and one import preview.
6. Repeat browsing and camera transitions for several minutes on an original 3DS if available. Report console model, launch format, tested title, visual faults, freezes and transfer outcome. Include any on-screen error text.


## Full interface acceptance

This revision compiled and packaged both launch formats and passed the focused tab/header formatting checks. Actual GPU presentation remains a hardware check.

Browse Games, Connect, Send and About with the shoulder buttons and touch controls. Expect the same readable system font, warm palette and button sizes throughout. Check the selected banner has a teal border without a red underline. Confirm Send review/cancel labels and existing touch areas still match. Open scanning, cancel with B, reopen and complete a QR scan. Expect the same header/theme around a continuously updating preview. Verify HOME/Resume and HOME/Close after scanning, then send one disposable copy and inspect Desktop's preview. Report the screen, launch format and exact visible fault if a transition or label fails.


The sending overlay uses the shared GPU theme with a determinate encrypted-byte bar and a receipt-wait stage. Its success and error panels use green and red fills respectively. Ordinary navigation resumes after the user acknowledges the result. Camera and APT lifecycle ownership remain independent of the overlay. Focused host send tests cover partial socket writes, progress callbacks, interrupted requests and authenticated receipt verification.


Link 0.17.0 adds original Send/Receive cards, the Copies catalog and receive-success actions using the same system font, renderer and artwork pipeline. Selected controls use blue plus borders/labels; success, warnings and errors retain semantic text with color. Catalog actions are blocked if the relevant screen cannot render. No new texture pipeline or copyrighted art was introduced. Physical wrapping/touch acceptance remains manual; see docs/LINK_RETURN.md for the checklist.
