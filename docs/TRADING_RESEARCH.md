# Pokémon Trading Mechanics: Generations I–V

Research reference and PKHeX.Core reuse assessment.

## Scope and distinction

- **Authentic trade:** Exchange between compatible games using their trading facilities.
- **Archive transfer:** Import, migration, copy, or reconstruction of Pokémon data without a normal reciprocal trade. Do not automatically trigger trade evolutions on archive import.

## Generation I: Red, Blue, Yellow

| Pokémon | Evolves into | Condition |
|---|---|---|
| Kadabra | Alakazam | Trade |
| Machoke | Machamp | Trade |
| Graveler | Golem | Trade |
| Haunter | Gengar | Trade |

No held items, Everstone, friendship system, or counterpart-specific evolution. Gen I–II exchange is subject to Time Capsule rules, not ordinary unrestricted intergeneration trading.

## Generation II: Gold, Silver, Crystal

The four Generation I trade evolutions remain.

| Pokémon | Evolves into | Held item |
|---|---|---|
| Poliwhirl | Politoed | King's Rock |
| Slowpoke | Slowking | King's Rock |
| Onix | Steelix | Metal Coat |
| Scyther | Scizor | Metal Coat |
| Seadra | Kingdra | Dragon Scale |
| Porygon | Porygon2 | Up-Grade |

Everstone prevents trade evolution, including Kadabra. Time Capsule trades impose species/move restrictions.

## Generation III: Ruby, Sapphire, Emerald, FireRed, LeafGreen

All earlier trade evolution lines remain, with these additions:

| Pokémon | Evolves into | Held item |
|---|---|---|
| Clamperl | Huntail | Deep Sea Tooth |
| Clamperl | Gorebyss | Deep Sea Scale |

The [Emerald](https://github.com/pret/pokeemerald/blob/master/src/pokemon.c) and [FireRed](https://github.com/pret/pokefirered/blob/master/src/pokemon.c) evolution routines check Everstone and consume the matching trade item. Preserve unrelated items. FireRed and LeafGreen restrict evolutions before the National Pokédex.

## Generation IV: Diamond, Pearl, Platinum, HeartGold, SoulSilver

Earlier trade evolutions remain.

| Pokémon | Evolves into | Held item |
|---|---|---|
| Rhydon | Rhyperior | Protector |
| Electabuzz | Electivire | Electirizer |
| Magmar | Magmortar | Magmarizer |
| Porygon2 | Porygon-Z | Dubious Disc |
| Dusclops | Dusknoir | Reaper Cloth |

Everstone ordinarily blocks trade evolution, **but not Kadabra**, which evolves despite holding it.

## Generation V: Black, White, Black 2, White 2

Earlier trade evolutions remain.

| Pokémon | Evolves into | Condition |
|---|---|---|
| Feebas | Milotic | Prism Scale |
| Boldore | Gigalith | Trade |
| Gurdurr | Conkeldurr | Trade |
| Karrablast | Escavalier | Trade specifically for Shelmet |
| Shelmet | Accelgor | Trade specifically for Karrablast |

Karrablast and Shelmet must be traded for each other. If **either** holds Everstone, **neither** evolves. Kadabra remains an Everstone exception.

## Everstone summary

| Generation | Ordinary trade evolution | Kadabra | Karrablast/Shelmet |
|---|---|---|---|
| I | Everstone unavailable | Evolves | Unavailable |
| II | Blocked by Everstone | Blocked | Unavailable |
| III | Blocked by Everstone | Blocked | Unavailable |
| IV | Blocked by Everstone | Evolves | Unavailable |
| V | Blocked by Everstone | Evolves | Neither evolves if either holds Everstone |

## Friendship, Pokédex, language, prerequisites

| Area | Gen I | Gen II | Gen III | Gen IV | Gen V |
|---|---|---|---|---|---|
| Friendship system | No | Yes | Yes | Yes | Yes |
| Held-item trade evolution | No | Yes | Yes | Yes | Yes |
| Counterpart-specific trade evolution | No | No | No | No | Yes |
| Language compatibility | Restricted | Restricted | Game/language-dependent | Broader international support | Broader international support |

- **Friendship:** Treat receiving ownership and friendship changes separately from evolution eligibility. Exact post-trade values for each game are **not verified in this report**.
- **Pokédex:** Distinguish species received and species subsequently evolved, including previously registered species. Exact update/animation order is **not verified**.
- **Language:** Japanese/international Gen I–II limitations differ from later generations. A complete game-by-language compatibility matrix is **not verified**.
- **Prerequisites:** Trading facilities, progression, partner compatibility, and hardware differ by title. Verify Time Capsule eligibility; Ruby/Sapphire/Emerald and FireRed/LeafGreen restrictions; Diamond/Pearl/Platinum and HeartGold/SoulSilver local/online facilities; and Black/White/Black 2/White 2 trading access. Exact badge, event, and facility unlock thresholds are **not verified** here.

## PKHeX.Core reuse assessment

| Component or capability | Assessment |
|---|---|
| `LegalityAnalysis` | Existing legality evaluation; not proof an authentic exchange occurred |
| `EvolutionChain` | Existing evolution-chain representation; useful for relationships |
| Evolution-method infrastructure | Potentially reusable; historical eligibility must be verified |
| Encounter and transfer verification | Useful for provenance, distinct from trade simulation |
| Language legality | Does not alone establish two-game trading compatibility |
| Everstone quirks, Gen III held items, counterpart pairing | Exact API coverage unverified |
| Friendship and Pokédex side effects | Exact API coverage unverified |
| Game-specific trade unlocks | Exact API coverage unverified |

**Key distinction:** A Pokémon that passes legality checks does not prove an authentic trade occurred. PKHeX.Core is promising for data structures and validation, but no complete historical trade engine is established by the reviewed source files.

## Authentic trade vs archive transfer

| Property | Authentic trade | Archive transfer |
|---|---|---|
| Two trading participants | Yes | Not necessarily |
| Reciprocal exchange | Yes | Not necessarily |
| Trade evolution | When requirements satisfied | Not inherently |
| Game trade prerequisites | Applicable | Not inherently |
| Ownership and Pokédex effects | According to game mechanics | Depends on import/migration mechanism |
| Historical trade glitches | Where applicable | Do not automatically apply |
| Provenance | Trade history | Preserve actual transfer/import history |

Official one-way migration, save editing, and authentic link trading are separate operations.

## Edge-case verification checklist

- Gen II Kadabra + Everstone: blocked.
- Gen III Kadabra, Machoke, Graveler and Haunter retain unrelated items. Everstone blocks evolution.
- Gen IV–V Kadabra + Everstone: evolves.
- Poliwhirl + King's Rock: Politoed on trade; without it, no trade evolution.
- Karrablast for unrelated Pokémon: no evolution.
- Karrablast ↔ Shelmet: counterpart condition met; Everstone on either prevents both evolutions.
- Time Capsule: enforce Gen I-compatible species and moves.
- FireRed/LeafGreen: verify National Pokédex progression restriction.
- International Gen I–II: verify language compatibility.
- Archive import: do not infer trade-triggered evolution.

## Open research items

1. Exact post-trade friendship values for each game.
2. Exact Pokédex registration and evolution ordering.
3. Full language compatibility matrices.
4. All game-specific trading unlock requirements.
5. Exact held-item consumption timing in each generation.
6. Which PKHeX.Core APIs, if any, already encode every historical exception.
7. Destination-game behavior when progression prevents an evolution.

## Sources

1. [Bulbapedia: Trade Evolution](https://bulbapedia.bulbagarden.net/wiki/Trade_Evolution)
2. [Bulbapedia: Methods of Evolution](https://bulbapedia.bulbagarden.net/w/index.php?title=Methods_of_evolution)
3. [Bulbapedia: Trading mechanics](https://bulbapedia.bulbagarden.net/wiki/Traded)
4. [Bulbapedia: Everstone](https://bulbapedia.bulbagarden.net/wiki/%E3%81%8B%E3%82%8F%E3%82%89%E3%81%9A%E3%81%AE%E3%81%84%E3%81%97)
5. [PKHeX.Core: LegalityAnalysis.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Legality/LegalityAnalysis.cs)
6. [PKHeX.Core: EvolutionChain.cs](https://github.com/kwsch/PKHeX/blob/master/PKHeX.Core/Legality/Evolutions/EvolutionChain.cs)

This is a research summary, not a complete independently verified per-title specification. No implementation was performed.
