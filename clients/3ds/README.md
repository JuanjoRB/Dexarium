# Dexarium Link 3DS

Games, Connect, Send, About and camera presentation share the citro2d GPU interface. See [renderer audit, memory budgets and hardware checks](UI_GPU.md).

### Test on hardware

1. Close the game. Copy [DexariumLink.3dsx](build/DexariumLink.3dsx) to `sdmc:/3ds/DexariumLink/DexariumLink.3dsx` and launch through Homebrew Launcher on a homebrew-enabled 3DS. Alternatively use [DexariumLink.cia](build/DexariumLink.cia) on a compatible system. Verify title ID `000400000FDE1600` is unused before installing. The ID is locally chosen.
2. Launch the newly built `artifacts/Dexarium.app`. Open a disposable collection. In Devices choose Dexarium Link 3DS and Start receiving on the private Wi-Fi address. Allow incoming connections on that network.
3. On the same LAN, select **Connect**, press A and point the outer camera at the QR in Devices. B cancels. For camera-free pairing, press X for discovery or Y for manual address entry, then enter the six digits shown in Devices. The code changes every 60 seconds. Expect Paired on both devices. Restart receiving for a new pairing or after expiry.
4. Select **Games** to browse covers with Left/Right. X rescans on Games. Tap a section, press L for the previous tab or R for the next tab. In **Send**, press A to review and B to cancel. Confirm no offer appears. Press A twice in Send to approve the transfer. Leave the cartridge in place. Expect Verified and a single Desktop preview with matching trainer, time and party. Approve locally, using Keep both for conflicts. START exits.
5. Repeat with a fresh session for installed Moon and a cartridge if available. Check the game still loads normally. Report launch format, game, medium, discovery/manual result, exact error or verification message and whether the preview matched. Omit the code and personal save.

### Camera verification

The scanner polls thread completion using exact success. A positive kernel timeout must keep the scan screen open. Run `make test-camera` for capture-loop regression checks covering hundreds of empty frames, invalid or unrelated QR codes, delayed frame events, cancellation, reopening, camera failure and exact thread completion.

On hardware, open Connect and scan. Keep the camera pointed away from any QR for at least 70 seconds and confirm the preview keeps updating. Show an unrelated QR, then Desktop's pairing QR and confirm only the pairing QR ends scanning. Press B on a separate attempt to return, reopen scanning and repeat. The scan has no overall duration limit. Camera buffer interruptions and three-second frame stalls trigger capture recovery. Two consecutive recovery attempts are allowed before a camera error is reported. Step 7 with 0x09401BFE means a frame could not be received after recovery. Report the exact camera step and hexadecimal result if setup fails. Camera access still requires hardware acceptance.

### Diagnose a failed transfer

In Desktop, open Devices and select **Copy receiver log** after a failed attempt. Paste the log and the exact 3DS message into your report. Include the title and whether it was installed or on a cartridge. The log stays in memory and is available after Stop until you close Desktop or replace it with a newer session. If the last event is pairing with no save upload, report whether the console displayed a read error or a network error.

Generation V–VII PC slots with species zero, valid record checksums and zero sanity are treated as empty even when metadata remains. Import and unrelated working-save operations preserve those bytes. Corrupted empty-looking records still fail validation.

### Send progress and results

The send screen is modal during save reading, encryption, upload and receipt verification. Its byte bar tracks the encrypted request payload sent over the socket. A full bar changes to Waiting for Desktop verification. Only an authenticated, matching SHA-256 receipt shows the green result panel. Other outcomes show a red panel with the error. Press A to dismiss the result. HOME and system closure continue to interrupt safely.

Desktop Devices shows a green connection notice after pairing and a green save-received notice after validation, with local import approval still required. Authentication, validation and upload failures show red. A rejected concurrent retry preserves the active upload state. A verified pending save keeps its success state even if receipt delivery fails.

Desktop uses the cartridge code already included in native Link metadata to distinguish HeartGold (`IPK`) from SoulSilver (`IPG`). The import preview shows the specific title and an approved import retains it after archive reopening. This is sender-reported identity, checked against the HGSS save layout. Unknown IDs retain the existing family label. Existing imported saves are not relabeled automatically, and no client update is required.

For hardware acceptance, send each available HGSS cartridge, confirm the exact title in the review preview, approve in a disposable archive, then close and reopen the archive. Expect the same title in Saves and Save Atlas, with unchanged original bytes. Report any incorrect title or missing Atlas association.

For hardware acceptance, pair and confirm Desktop's green connection notice. Send a copy, press ordinary controls while it waits and verify they do not navigate or dismiss the send screen. Expect byte progress, then a green verified result and Desktop's green receipt notice. On a fresh session, enter one wrong manual code and verify Desktop shows a red failure. For a send failure, pair, stop receiving on Desktop, then send from the console and expect a red result after the network timeout. Check the receiver log and avoid duplicate import approval. Report any missing progress, mismatched result color or input that escapes the modal screen.

### HOME, sleep and closing

HOME suspension and lid sleep cancel camera capture and invalidate a completed pairing. Return to Dexarium and pair again. Network send/receive and discovery loops now process HOME and exit requests between bounded socket waits. If interrupted while sending, check Desktop for a received preview before starting a fresh session. An interrupted transfer is never automatically resubmitted after suspension.

To verify on hardware, launch the CIA and press HOME from Games, close Dexarium from HOME, then open FTPD. Repeat from camera scanning and during a send. Also test HOME then Resume, and closing/reopening the lid. Expect a clean return, a responsive HOME Menu and a fresh pairing requirement. Confirm any received save appears once and that cancellation leaves scanning reusable. Record the launch format, screen/operation, and whether Resume or Close was selected. 3DSX behavior depends on its launcher, so test that launch path separately.

### Scope

Hardware acceptance is pending. The client targets retail and installed X/Y, Omega Ruby/Alpha Sapphire, Sun/Moon and Ultra Sun/Ultra Moon. It also includes readers for the nine mainline DS cartridges from Diamond through White 2 and six specific 32 KiB VC IDs listed in games.c. Other regions, injects, GBA VC and different sizes are outside this build. Access depends on FS, AM, PS and for DS, PXI permissions. Only decrypted save bytes enter the existing Desktop validator. Public builds use original placeholder covers; authorized local artwork is optional. See NOTICE for artwork sources.

### Build and protocol

Use devkitPro devkitARM, libctru, citro2d, citro3d, tex3ds, 3dsxtool, bannertool 1.2.3, makerom 0.19.0, Python 3, GNU Make (3.81 or newer), curl and shasum. Put the tools and devkitARM/bin on PATH, set `DEVKITPRO` if it is not `/opt/devkitpro`, and run `make -j2` here. `MAKEROM=/path/to/makerom` is also supported. Outputs are `build/DexariumLink.3dsx` and `build/DexariumLink.cia`. The Makefile downloads and verifies pinned Mbed TLS source before extraction. See NOTICE for attribution. For host interoperability run `make build/vector` here, then from the project root run:

```sh
DEXARIUM_VECTOR="$PWD/clients/3ds/build/vector" dotnet test tests/Dexarium.Integration.Tests --filter FullyQualifiedName~NativeLinkTests
```

### Public builds and optional local covers

A clean checkout builds with 23 original, numbered Dexarium cartridge placeholders. No proprietary cover images or image downloads are required. Their order and 116×116 RGB565 layout match the local-cover pipeline, including the packed GPU sheets. The placeholder generator is redistributable under the project GPL-3.0-or-later license. Generated pixels and build outputs remain ignored by Git.

Authorized artwork is opt-in. To reuse an existing local blob, run `make COVER_SOURCE=covers.rgb565`. For local PNGs on macOS, retain the existing conversion workflow:

```sh
cd clients/3ds
python3 convert_covers.py /absolute/path/to/authorized-3ds-pngs /absolute/path/to/authorized-ds-vc-pngs
make -j2 COVER_SOURCE=covers.rgb565
```

The first directory supplies `X.png`, `Y.png`, `Omega Ruby.png`, `Alpha Sapphire.png`, `Sun.png`, `Moon.png`, `Ultra Sun.png` and `Ultra Moon.png`. The second supplies the other 15 exact filenames listed in `convert_covers.py` (`NAMES`), including `Black2.png` and `White2.png`. The converter uses macOS `sips`; public placeholder builds do not. Rerun conversion after editing local PNGs. Make then regenerates the embedded RGB565 copy and GPU outputs. Never publish artwork-containing binaries without appropriate permission. Plain `make` switches back to placeholders even when a local blob exists. No source artwork is overwritten.

Run `make test-covers test-texture test-ui` for cover build dependencies, deterministic placeholders, source switching, texture orientation, pixel conversion and GPU-sheet bounds. On hardware, launch a placeholder build, browse every available title, and confirm a numbered cover, correct game label and selection feedback. Verify the QR preview and one save upload still work. Hardware rendering and transfers require separate acceptance.

DX3/1 announces the TCP port on UDP 35816. During discovery the console also broadcasts a probe to UDP 35817 and Desktop replies directly to the console. Discovery is untrusted. QR pairing carries a random 128-bit session secret. Manual pairing uses SRP-6a with the RFC 5054 2048-bit group and SHA-256. The receiver checks the code window again at key confirmation. Established transfers keep their session key. Each ChaCha20-Poly1305 key is SHA-256 over a one-byte role followed by the binary secret. POST /link/pair carries a 12-byte random challenge and role 1 empty-message tag. Desktop returns the role 2 tag for the same challenge. POST /link/save uses a fresh 12-byte nonce, role 3 ciphertext and 16-byte tag. Plaintext contains 16 ASCII hex title digits, a medium byte (0 installed, 1 CTR, 2 DS) and save bytes. DS IDs encode the four-byte game code. Role 4 returns the encrypted SHA-256 and tag under the upload nonce. Both use the pairing challenge as associated data. Retries reuse the exact frame. A receipt confirms verified delivery only. Metadata is sender-reported. Session expiry, stop or import ends reception. Keep the code private. The protocol has no forward secrecy.
