# PKHeX.Core Generation V Research Report

**Repository:** [kwsch/PKHeX](https://github.com/kwsch/PKHeX)  
**Scope:** Pokémon Black/White (BW), Black 2/White 2 (B2W2)  
**Status:** Partial source verification. The repository and several source files were inspected through GitHub indexing, but a complete source checkout was unavailable.

**Verification labels:** ✅ Verified directly; ◐ partially verified; ⚠️ assumption or pending inspection.

## 1. Generation V save APIs

| Source path | Responsibility | Status |
|---|---|---|
| `PKHeX.Core/Saves/SAV5.cs` | Shared Generation V save functionality | ◐ |
| `PKHeX.Core/Saves/SAV5BW.cs` | Black/White save implementation | ✅ |
| `PKHeX.Core/Saves/SAV5B2W2.cs` | Black 2/White 2 implementation | ✅ |
| `PKHeX.Core/Saves/Access/SaveBlockAccessor5BW.cs` | BW block access | ✅ |
| `PKHeX.Core/Saves/Access/SaveBlockAccessor5B2W2.cs` | B2W2 block access | ✅ |
| `PKHeX.Core/Saves/Access/ISaveBlock5BW.cs` | BW block interface | ✅ |
| `PKHeX.Core/Saves/Access/ISaveBlock5B2W2.cs` | B2W2 block interface | ✅ |

Sources: [Saves directory](https://github.com/kwsch/PKHeX/tree/master/PKHeX.Core/Saves), [B2W2 block accessor](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Access/SaveBlockAccessor5B2W2.cs).

### Confirmed declaration

```csharp
public sealed class SaveBlockAccessor5B2W2(SAV5B2W2 sav)
    : ISaveBlockAccessor<BlockInfoNDS>,
      ISaveBlock5BW,
      ISaveBlock5B2W2
```

This confirms the B2W2 accessor implements both shared BW and B2W2-specific interfaces. Exact public constructors, export methods, trainer setters, and box/party mutation signatures remain unverified.

## 2. Save blocks and checksums

**Source:** `PKHeX.Core/Saves/Access/SaveBlockAccessor5B2W2.cs`

```csharp
private static readonly BlockInfoNDS[] BlocksB2W2 =
[
    new(0x00000, 0x03E0, 0x003E2, 0x25F00),
    new(0x00400, 0x0FF0, 0x013F2, 0x25F02),
    new(0x01400, 0x0FF0, 0x023F2, 0x25F04),
];
```

The source labels these entries box names, Box 1, and Box 2. Exact `BlockInfoNDS` argument semantics need inspection.

**Checksum source:** `PKHeX.Core/Saves/Util/Checksums.cs`

```csharp
public static ushort CRC16_CCITT(ReadOnlySpan<byte> data)
```

The implementation initializes two bytes to `0xFF` and iterates over the data. Its presence does **not** prove every Gen V block uses this algorithm. [Checksum source](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Saves/Util/Checksums.cs).

### Preservation risks

- **High:** Editing block bytes without updating required checksums.
- **High:** Applying BW offsets to B2W2.
- **High:** Rebuilding saves from only known fields and losing unknown data.
- **Needs testing:** DLC region modification and redundant save-data handling.

Prefer copy-based edits preserving untouched byte regions.

## 3. `.sav` and `.dsv` wrappers

The [repository README](https://github.com/kwsch/PKHeX) lists both formats as supported.

Inspection targets:

- `PKHeX.Core/Saves/Util/SaveUtil.cs`
- `PKHeX.Core/Saves/Util/SaveFinder.cs`
- `PKHeX.Core/Saves/Util/SaveExtensions.cs`

**Not verified:** `.dsv` metadata stripping, wrapper restoration, detection by extension versus binary signature, or preservation of emulator-specific trailing bytes. Test wrapper byte preservation independently of save semantic round-tripping.

## 4. `.pk5` and `.ek5` serialization

The README confirms individual Pokémon entity files and cross-generation conversion, but the exact Gen V serialization code was not retrieved.

**Source search targets, not verified signatures:** `PK5`, `PokeCrypto`, `EncryptArray5`, `DecryptArray5`, `EncryptedPartyData`, `DecryptedPartyData`.

**Test requirements:**

1. Preserve untouched Pokémon fields.
2. Distinguish encrypted and decrypted representations.
3. Detect double encryption/decryption.
4. Preserve party-only information where applicable.
5. Validate checksums after mutations.

Exact file sizes, entry points, and offsets remain unverified.

## 5. Generation-specific attributes

| Attribute | Status |
|---|---|
| Trainer ID / Secret ID | Not inspected |
| Origin game | Not inspected |
| Met location / encounter information | Not inspected |
| Poké Ball | Not inspected |
| Nature, ability, ability slot | Not inspected |
| Hidden Ability representation | Not inspected |
| Ribbons | Not inspected |
| Held items | Not inspected |
| Pokédex state | Partially verified |
| B2W2-specific save features | Partially verified |

**Existing test:** `Tests/PKHeX.Core.Tests/Saves/SAV5DLC.cs`

```csharp
var sav = new SAV5B2W2();
byte[] data = new byte[PokeDexSkin5.SIZE];
sav.SetPokeDexSkin(data);
```

The test references offset `0x6D800` and contains `SetPokeDexSkin_RecomputesChecksumAfterSettingAvailabilityFlag()`. [Test source](https://github.com/kwsch/PKHeX/blob/master/Tests/PKHeX.Core.Tests/Saves/SAV5DLC.cs).

## 6. Trading restrictions

**⚠️ Not verified from inspected implementation.** Separate game compatibility (species, moves, forms, items) from PKHeX legality (origin and history consistency). Inspect `PKHeX.Core/Legality/` and locate exact validators. A serializer accepting a Pokémon does not establish that it is legal or tradable.

## 7. Generation IV → V Poké Transfer

**⚠️ Transfer implementation not directly inspected.** Cross-generation conversion is described in the README, but the Gen IV → V path and its exact requirements remain unverified.

Investigate: Gen IV decoding; Gen V conversion; transfer/met-location handling; origin and met-level metadata; held items; moves; abilities and forms; ribbons; and transfer eligibility restrictions.

**Preservation risk:** A structurally valid `.pk5` need not accurately represent a legitimately transferred Gen IV Pokémon.

## 8. Test fixtures

**Proposed fixtures, not confirmed to exist:**

| Fixture | Purpose |
|---|---|
| `bw-clean.sav` | BW detection and round-trip |
| `b2w2-clean.sav` | B2W2 detection and round-trip |
| `bw-desmume.dsv` | Emulator wrapper preservation |
| `b2w2-desmume.dsv` | B2W2 wrapper handling |
| `pk5-decrypted.pk5` | Pokémon serialization round-trip |
| `pk5-encrypted.ek5` | Encrypted serialization |
| `pk5-party.pk5` | Party-only data preservation |
| `gen4-transfer-source.pk4` | Gen IV conversion input |
| `gen4-transfer-expected.pk5` | Expected converted output |
| `b2w2-pokedex-skin.sav` | DLC checksum regression |

**Existing verified test:** `Tests/PKHeX.Core.Tests/Saves/SAV5DLC.cs`, method `SetPokeDexSkin_RecomputesChecksumAfterSettingAvailabilityFlag()`.

**Suggested assertions:** unchanged semantic round-trips; minimal changed byte regions; valid block checksums; field preservation; encryption/decryption round-trips; supported Gen IV attributes retained; unsupported transfers rejected or identified.

## 9. Conclusions

**Verified:** Distinct BW/B2W2 save implementations; dedicated B2W2 accessor implementing shared interfaces; explicit block metadata; CRC16-CCITT helper; advertised `.sav`/`.dsv` support; existing `SetPokeDexSkin` test.

**Still unverified:** Exact export/checksum methods; `.dsv` wrapper behavior; `.pk5`/`.ek5` serialization methods and layouts; trading validators; Poké Transfer implementation and restrictions.

**Overall:** PKHeX.Core has an identifiable Generation V architecture, but the inspected evidence is insufficient to certify lossless serialization or accurate Poké Transfer behavior. A pinned full repository checkout and direct method tracing are the next priorities.

**Research limitation:** GitHub-indexed source was inspected; a full checkout attempt failed. This is a preliminary source-grounded report, not a line-by-line audit.
