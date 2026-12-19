# Checkpoint chlink and wireless transfer: source review

**Scope:** Checkpoint 3DS wireless backup transfer and PC `chlink`, with C# receiver requirements. **Pre-implementation notes.**

**Revision anchor:** repository `master` displayed commit [`740f221a853db784401458fe74276977afcfa8b0`](https://github.com/BernardoGiordano/Checkpoint/commit/740f221a853db784401458fe74276977afcfa8b0) during research. **Important:** the inspected individual source pages were served at `master`, not verified byte-for-byte at this SHA. Pin and diff this revision before implementing. Labels: **Verified** = visible source/official README; **Partial** = source visible but exact behavior not fully traced; **Unverified** = needs pinned source inspection.

## Task 015 implementation verification

The [3DS sender](https://github.com/BernardoGiordano/Checkpoint/blob/740f221a853db784401458fe74276977afcfa8b0/3ds/source/transfer.cpp), [chlink sender](https://github.com/BernardoGiordano/Checkpoint/blob/740f221a853db784401458fe74276977afcfa8b0/tools/chlink/send.go) and [response models](https://github.com/BernardoGiordano/Checkpoint/blob/740f221a853db784401458fe74276977afcfa8b0/tools/chlink/meta.go) were inspected at the pinned revision. Both senders specify Content-Length and X-CP-Token and send multipart meta then file. Loopback tests exercise this framing and JSON responses. Physical Checkpoint and live chlink interoperability remain unverified. See [receiver limits and acceptance steps](../README.md#dexarium-link).

## Source map

- [`tools/chlink/README.md`](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/README.md): documented CLI and protocol overview.
- [`tools/chlink/main.go`](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/main.go): command dispatch; `defaultPort = 8000`.
- [`tools/chlink/send.go`](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/send.go): `cmdSend`, payload packaging, PIN and metadata options.
- [`tools/chlink/receive.go`](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/receive.go): `cmdReceive`, receiver validation and persistence.
- [`tools/chlink/meta.go`](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/meta.go): `Meta`, `InfoResponse`, `UploadResponse` JSON models.
- [`tools/chlink/info.go`](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/info.go): `cmdInfo` and discovery request.
- `tools/chlink/{common.go,infer.go,zipwriter.go,zipextract.go,ziputil.go}`: networking, layout inference, archive creation/extraction; **exact internal methods not fully inspected**.
- `tools/chlink/{e2e_test.go,infer_test.go,zipwriter_test.go}`: existing test sources, exact cases not audited.
- `3ds/source/` and `3ds/include/`: console server, receive UI and network configuration must be traced at the pinned SHA; **exact implementation filenames not verified**.

## Transport and endpoints

**Verified:** HTTP/1.1, multipart upload, four-digit PIN, default port **8000**, configurable in console Settings > Network > Server port (applies on next launch). The documented receiver implements `GET /transfer/info` and `POST /transfer/upload`. [chlink README](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/README.md), [receiver](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/receive.go).

**Verified response models:** `InfoResponse` includes JSON `device`, `version`, `freeSpaceBytes`; `UploadResponse` includes optional `savedPath` and `error`. Other info fields and exact HTTP status codes need verification from full source. [meta.go](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/meta.go).

**Verified multipart metadata:** a part named `meta` contains JSON fields:

```json
{
  "titleId": "0004000000000000",
  "titleName": "Example title",
  "dataType": "save",
  "backupName": "Example backup",
  "isZip": true,
  "fileBytesTotal": 0,
  "fileName": "backup.zip",
  "timestamp": "<source-defined timestamp>"
}
```

**Note:** This is a *schema illustration*, not a captured request; the example ID, names, byte count and timestamp are placeholders. `titleId` is 16 uppercase hexadecimal characters or empty; `dataType` is `save` or `extdata`. [meta.go](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/meta.go).

**Unverified wire details:** exact upload file-part name, PIN header/form field name, content types, JSON success/error examples, status-code mapping, info size-cap field, and whether requests require specific header ordering. These must be extracted from `send.go`, `receive.go`, and the 3DS server before claiming wire compatibility.

## PIN, payload and ZIP

- **Verified:** Console Receive displays a random four-digit PIN unless Settings > Network > Receive PIN fixes it. PC receiver `cmdReceive` can generate a PIN via cryptographic randomness; receiver source describes **constant-time PIN comparison**. Treat PIN as a short-lived LAN authorization token, **not encryption**. [README](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/README.md), [receive.go](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/receive.go).
- **Verified:** Folder payloads become **store-mode ZIP** (uncompressed entries); a folder with exactly one file and no subfolders is sent raw; single files are raw; existing `.zip` files are sent as-is. Receiver source documents ZIP traversal rejection, CRC verification via Go `archive/zip`, temp-file streaming and serialized uploads. [README](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/README.md), [receive.go](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/receive.go).
- **Partial:** Exact ZIP entry prefix, directory entry rules, UTF-8 filename flags, timestamps, CRC framing, ZIP64 support and extraction collision rules were not audited. Do not assume generic ZIP creation produces console-compatible bytes.
- **Verified:** The CLI describes a **32 MiB** console upload cap and `--force` to override the sender's cap precheck; the sender source defines `assumedCap = 32 * 1024 * 1024` when info reports zero. This is not proof that console-side cap can be bypassed. [send.go](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/send.go).

## Title metadata, 3DS behavior, errors

- **Verified:** `chlink` infers title ID/name, save versus extdata, and backup name from `Checkpoint/{saves,extdata}/<title folder>/<backup folder>`; CLI overrides include `--title-id`, `--title-name`, `--type`, `--backup-name`. A missing installed-title match falls back to the title whose backup list opened Receive, or to a standalone folder if none. [README](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/README.md).
- **Verified:** PC receive layout defaults to `<out>/<saves|extdata>/<titleId titleName>/<backupName>/`; options include `--flat`, `--keep-zip`, `--no-extract`, `--once`. [README](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/README.md).
- **Verified receiver design:** same-name backup folder replacement, ZIP path traversal checks, CRC checks, constant-time PIN check and single-upload serialization are described in `receive.go` comments. **Unverified:** precise console prompts, timeout handling, HTTP error codes, cancellation behavior, partial-upload cleanup, and filesystem rollback guarantees.

## Minimum C# desktop receiver (design requirements only)

1. Bind an **HTTP/1.1** listener on a user-selected LAN interface and configurable port (default 8000); expose `/transfer/info` and `/transfer/upload`.
2. Display a cryptographically generated **four-digit PIN**; validate in constant time after confirming the exact wire field in source.
3. Accept and parse multipart form data; deserialize the `meta` JSON schema; stream the payload into a bounded temporary file.
4. Enforce a configurable size limit, one upload at a time, safe title/backup names, path containment and no ZIP traversal; verify ZIP CRCs and support store-mode ZIP plus raw single-file payloads.
5. Preserve title ID, title name, save/extdata classification, backup name and raw payload. Commit output only after validation; avoid silent overwrite and return protocol-compatible JSON/errors.
6. Test against a real 3DS Checkpoint Receive/Send session and chlink's `e2e_test.go`, including wrong PIN, malformed multipart, oversized upload, corrupt ZIP, duplicate names, disconnect and Unicode paths.

These are **recommended implementation responsibilities**, not an assertion that the exact request parser and response status mapping have been verified. The wire field names and console-side source must be audited first.

## Licensing and compatibility

- **Verified:** Repository license is **GNU GPL v3.0**. Copying/adapting GPL-covered code into a distributed C# application raises GPL compliance obligations; independent interoperability work requires separate legal evaluation. [LICENSE](https://github.com/BernardoGiordano/Checkpoint/blob/master/LICENSE).
- **Verified:** Checkpoint supports 3DS CFW/Rosalina Homebrew Launcher, not `*hax` launchers. `chlink` is a Go standard-library CLI for Windows, macOS and Linux. [Checkpoint README](https://github.com/BernardoGiordano/Checkpoint), [chlink README](https://github.com/BernardoGiordano/Checkpoint/blob/master/tools/chlink/README.md).
- **Limitations:** Local-network HTTP and four-digit PIN are not transport encryption; use a trusted network. Verify version compatibility and console firmware/build against the pinned revision. This protocol transfers **backup files**, not live save-memory objects or PKHeX Pokémon entities.

## Verification gaps before coding

**Critical unresolved:** exact PIN carrier, multipart file field, HTTP status/error matrix, `GET /transfer/info` complete schema, ZIP encoding details, 3DS-specific server functions and behavior, and exact source tree at pinned SHA. Do not call this a byte-exact protocol specification until those are traced and confirmed with packet/golden fixtures.
