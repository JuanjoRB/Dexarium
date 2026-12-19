# Sprite resolution audit

PKHeX.Core 26.12.2.0. Manifest SHA-256 FACB0C48A2F47E3D64E45B83B091E9DCED2F47ACD5F43869CE8C6F9D3944B2F6.
Installed entries 3402. Species 1–807 across 17 personal tables. Each table/form candidate is checked against pinned IsPresentInGame and FormConverter APIs.

| Front requests | Before | After |
| --- | ---: | ---: |
| Unresolved, including palette and gender requests | 2412 / 56778 | 0 / 56778 |
| Resolved under a different form key | 102 | 0 |

Counts repeat game contexts deliberately. Requests are regular/shiny × neutral/male/female resolver probes, including neutral fallback for species without separate gender art. Gender requests try the exact gender then neutral artwork. No shiny-to-regular or back-to-front substitutions occur.
All back requests remain unavailable because this installed pack contains front artwork only. Battle-only forms are enumerated separately from collection requirements.

## Incorrect mappings corrected

Context-specific engine form names replace the former Gen9a lookup. Canonical aliases cover Pikachu costumes/caps, Spiky-eared Pichu, Arceus ???, Basculin stripes, Genesect drives, Ash Greninja, Poké Ball Vivillon, Zygarde, Totem species, Oricorio, Own Tempo Rockruff and Minior.

## Intentional visual aliases

Mothim Plant/Sandy/Trash share the same appearance. Scatterbug and Spewpa pattern indices share their species front. Their distinct collection identities remain in engine observations and numeric form indices.

## Remaining front artwork gaps

| Species | Form | Game contexts |
| --- | --- | --- |
| — | None among enumerated storable candidates | — |

## Battle-only / unsupported collection forms

| Species | Form | Front artwork |
| --- | --- | --- |
| 351 | 1 Sunny | Available |
| 351 | 2 Rainy | Available |
| 351 | 3 Snowy | Available |
| 421 | 1 Sunshine | Available |
| 555 | 1 Zen | Available |
| 648 | 1 Pirouette | Available |
| 3 | 1 Mega | Available |
| 6 | 1 Mega X | Available |
| 6 | 2 Mega Y | Available |
| 9 | 1 Mega | Available |
| 65 | 1 Mega | Available |
| 94 | 1 Mega | Available |
| 115 | 1 Mega | Available |
| 127 | 1 Mega | Available |
| 130 | 1 Mega | Available |
| 142 | 1 Mega | Available |
| 150 | 1 Mega X | Available |
| 150 | 2 Mega Y | Available |
| 181 | 1 Mega | Available |
| 212 | 1 Mega | Available |
| 214 | 1 Mega | Available |
| 229 | 1 Mega | Available |
| 248 | 1 Mega | Available |
| 257 | 1 Mega | Available |
| 282 | 1 Mega | Available |
| 303 | 1 Mega | Available |
| 306 | 1 Mega | Available |
| 308 | 1 Mega | Available |
| 310 | 1 Mega | Available |
| 354 | 1 Mega | Available |
| 359 | 1 Mega | Available |
| 380 | 1 Mega | Available |
| 381 | 1 Mega | Available |
| 445 | 1 Mega | Available |
| 448 | 1 Mega | Available |
| 460 | 1 Mega | Available |
| 681 | 1 Blade | Available |
| 716 | 1 Active | Available |
| 15 | 1 Mega | Available |
| 18 | 1 Mega | Available |
| 80 | 1 Mega | Available |
| 208 | 1 Mega | Available |
| 254 | 1 Mega | Available |
| 260 | 1 Mega | Available |
| 302 | 1 Mega | Available |
| 319 | 1 Mega | Available |
| 323 | 1 Mega | Available |
| 334 | 1 Mega | Available |
| 362 | 1 Mega | Available |
| 373 | 1 Mega | Available |
| 376 | 1 Mega | Available |
| 382 | 1 Primal | Available |
| 383 | 1 Primal | Available |
| 384 | 1 Mega | Available |
| 428 | 1 Mega | Available |
| 475 | 1 Mega | Available |
| 531 | 1 Mega | Available |
| 719 | 1 Mega | Available |
| 658 | 2 Active | Available |
| 718 | 4 Complete | Available |
| 746 | 1 School | Available |
| 774 | 0 M-Red | Available |
| 774 | 1 M-Orange | Available |
| 774 | 2 M-Yellow | Available |
| 774 | 3 M-Green | Available |
| 774 | 4 M-Blue | Available |
| 774 | 5 M-Indigo | Available |
| 774 | 6 M-Violet | Available |
| 778 | 1 Busted | Available |
| 778 | 3 *Busted | Available |
| 800 | 3 Ultra | Available |

## Limits

Personal tables establish data-format presence, not obtainability or legality. Battle-only forms may be previewed but are excluded from completion requirements. Unknown and out-of-range forms keep the placeholder. Numeric form indices without game context are not guessed where ambiguous (especially Pikachu and Generation IV Arceus).
The National collection registry uses its existing latest-context form list. Historical forms omitted there can still render from save or Bank entities using their own context. No collection identity migration is performed.
Saves, Bank and Inspector observations use the engine's context mapping. Pokédex uses canonical registry keys. All four resolve through Workspace.Sprite and the same catalog. No save, archive or installed asset was changed.
