# Event Triggers: Traits Earned Through Life

---

## ◆ Overview

When something significant happens in your colony, a blue letter arrives in the top right. Open it and you get a **choice of three** — pick one trait, and it stays with that colonist for the rest of their life.

This is the fifth route after the four covered in [How to obtain traits](ch5_howto). The difference: event traits are bound to **what actually happened**, rather than being scattered at random the way natural generation is. A wedding, a legendary item made by hand, a return from the brink of death — moments like these leave a mark, and a mark deserves a trait.

---

## ◆ The Thirteen Events

| Event | Trigger | Chance | DLC required |
| :--- | :--- | :--- | :--- |
| **Marriage** | Wedding completed; rolled separately for bride and groom | 50% | — |
| **New mother** | The one who gave birth | 100% | Biotech |
| **Back from the dead** | On being resurrected | 20% | — |
| **Knighted** | First knighthood | 100% | Royalty |
| **A relative dies** | On a relative's death, for each surviving relative | 5% | — |
| **Both parents gone** | When both parents have died | 100% | — |
| **Legend born** | Personally crafting a legendary item | 100% | — |
| **Flash of insight** | Gaining any inspiration | 5% | — |
| **Psychic bonded** | Forming a psychic bond; rolled for both parties | 100% | Biotech |
| **Witnessed flesh shaping** | Someone on the map casts flesh shaping | 10% | Anomaly |
| **Under the aurora** | While an aurora is active | 5% | — |
| **Standing on ruins** | After repelling a mech cluster or clearing an insect hive | 5% | — |
| **The silent companion** | On bonding with an animal | 20% | — |

Events whose DLC is missing never fire at all — no letter, no leftover state.

---

## ◆ How One Event Plays Out

1. **Trigger check** — only free colonists of the player faction qualify. Slaves, prisoners, guests, allies and any NPC are excluded entirely.
2. **Letter delivered** — a blue envelope appears in the top right.
3. **Open it** — three candidate traits, each coloured by [rarity](ch2_rarity); hover for the full description.
4. **Choose** — the trait is applied immediately and a result notice pops up.
5. **Or delay** — press Delay to close the window; the letter stays in the corner and can be reopened at any time.

Candidates are weighted by trait refresh rate, so the refresh-rate multipliers in the options do affect them. The three candidates in one letter never repeat, and never include something the colonist already has, something that conflicts, or something their disabled work types rule out — you will not be offered a trait that cannot function.

---

## ◆ Three Easy Mistakes

### One letter, one chance — used up on delivery

The moment the envelope is sent, the chance is already recorded: **each colonist gets one shot per event, ever**. There is no cooldown and no second letter.

So treat "ignored the letter", "deleted it" and "delayed and forgot to reopen it" all as "spent the chance". When the letter is still sitting in the corner, open it.

### "Everyone" does not mean "everyone gets one"

Events that fire on a group — Under the aurora, Witnessed flesh shaping — roll the chance **separately for each qualifying colonist** (5% / 10%). One aurora may touch a single person, or nobody at all.

### Chances do not stack

"Wedding 50%" means the bride and the groom each roll 50% **independently**, not that the pair is guaranteed one between them. A wedding where neither triggers is entirely normal.

---

## ◆ Two Switches

**Options → Event control → Game events** lists every event and lets you turn them off individually. A disabled event stops firing; re-enable it on the same page.

**Options → Other → Random event trait selection** skips the three-choice popup and hands out a trait at random, with a result notice. Handy if popups interrupt your flow — at the cost of losing the choice.

> Both switches take effect immediately; no restart needed.

---

## ◆ Which Traits Do Events Offer?

· **Marriage, A relative dies** → candidates come from the **whole-game trait pool**, including vanilla and other mods' traits

· **The other eleven** → candidates come from **this mod's trait pool**

The pool key lives in each event def's `choiceTraitPoolKey` field. For patches and modpacks, changing that one field re-targets an event's candidate range.

---

## ◆ Related Pages

· [How to obtain traits](ch5_howto) — natural generation, extractor, Character Editor, dev console
· [Trait tag system](ch3_trait_tags) — what those coloured badges on candidates mean
· [Rarity quick table](ch2_rarity) — why some options are white and others orange
