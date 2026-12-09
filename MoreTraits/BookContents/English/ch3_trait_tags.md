# Trait Tag System

---

## ◆ Overview

Across the trait list, the codex and hover tooltips you will see a row of coloured badges — "Personality", "Combat", "Production" and so on. These are **trait tags**.

A tag answers "which area of the game does this trait act on" — **not** "how strong is it". For strength, see the [rarity quick table](ch2_rarity). A trait can carry several tags at once; tags are not mutually exclusive and there is no "pick only one" rule.

Tags serve three purposes here:

· **Classification**: tell at a glance what a trait is about, without reading every description

· **Filtering**: narrow the trait list to one category with the "pool" filter

· **A little gameplay impact**: a couple of tags do feed specific mechanics (see "What tags actually affect" below)

> Do not confuse the three kinds of "tag": **trait tags** (this page) describe function; **rarity colours** describe power tier; **"Unlocked by: XXX"** describes which DLC is required. They are unrelated and use separate palettes.

---

## ◆ The Nine Built-in Tags

| Tag | defName | Meaning |
| :--- | :--- | :--- |
| <span style="color:#FF6B9D; font-weight:bold">Personality</span> | `QING_TraitTag_Personality` | Traits that shape character, mood and social inclination. |
| <span style="color:#E04B4B; font-weight:bold">Combat</span> | `QING_TraitTag_Combat` | Traits affecting shooting, melee, damage taken or battlefield behaviour. |
| <span style="color:#E0A93B; font-weight:bold">Production</span> | `QING_TraitTag_Production` | Traits affecting crafting, construction, gathering, cooking or research speed. |
| <span style="color:#4BA3E0; font-weight:bold">Social</span> | `QING_TraitTag_Social` | Traits affecting opinion, social checks, trade prices or recruitment. |
| <span style="color:#9C6BE0; font-weight:bold">Spiritual</span> | `QING_TraitTag_Spiritual` | Traits affecting psychic sensitivity, meditation, psycasting or mental states. |
| <span style="color:#4BBE6B; font-weight:bold">Survival</span> | `QING_TraitTag_Survival` | Traits affecting temperature tolerance, disease, toxins, food or rest efficiency. |
| <span style="color:#B07A5A; font-weight:bold">Constitution</span> | `QING_TraitTag_Constitution` | Traits rooted in bloodline, xenotype body, synthetic modification or innate build. |
| <span style="color:#6B7B8C; font-weight:bold">Industrial</span> | `QING_TraitTag_Industrial` | Traits that cannot stand without electricity, machinery, chemical synthesis, genetic engineering or bionics. |
| <span style="color:#7A6B8C; font-weight:bold">Experience</span> | `QING_TraitTag_Experience` | Traits that require a stretch of lived experience: a career, a title, trauma, modification, an anomaly encounter. |

Most traits carry one to three tags. "Sharpshooter", for example, sits in both Combat and Constitution — it changes shooting and depends on the body. A trait with four or more tags usually means the design is spread too thin to hold one central idea.

---

## ◆ Where to See Them

· **Tooltips**: the "Trait pools: Personality, Combat" line at the end of a trait's tooltip. If you would rather not see it, turn off **Show trait pool tags** under Options → Other. Turning it off only hides the line; it changes no draw logic.

· **Trait list**: Options → Trait settings → **Trait list**. The "pool" dropdown at the top narrows the list to a single tag pool.

· **Codex**: tagged entries show their coloured badge.

> The underlying pool key is `QING_Pool_Tag:<tag defName>`. The dropdown shows the tag's label, so you never have to remember the internal string.

---

## ◆ What Tags Actually Affect

**Most tags only classify; they take no part in mechanic calculations.** They do not change a trait's spawn chance and do not prevent two traits from coexisting.

Only two tags have real gameplay consequences:

### Experience

Traits tagged "Experience" require a stretch of life behind them (Imperial fugitive, Bloody forgiveness, Flesh warp and so on). A child should not plausibly own one, so they are filtered out of the **growth moment** three-choice roll and the candidate count is topped up from the rest.

The switch is Options → Other → **Exclude Experience-tagged traits**. With it on, growth moments at ages 7 / 10 / 13 / 18 will not offer these traits.

> Vanilla growth moments ignore this mod's refresh-rate settings, so lowering the rate does not hold them back — use this switch instead.

### Industrial

Traits tagged "Industrial" depend on electricity, machinery, chemical synthesis, genetic engineering or bionics. In a tribal or medieval run they are legal but out of place.

There is **no** one-click disable. The intended route: Options → Trait settings → Trait list, filter the list to the Industrial pool, then disable them one by one. The disabled state is saved with your game, so you need not redo it next session.

---

## ◆ Creating Your Own Tags

Options → Trait settings → **Tag management**.

· Up to **3** custom tags at a time, defaulting to grey `#9A9A9A`. Rename, recolour or delete them at any point.

· "+ New tag" creates one. Deleting a tag only removes the trait → tag assignment; the traits themselves are untouched.

· To tag traits: press "Set tags" on a row in the trait list. A checklist opens — click once to light a tag, click again to grey it out, **effective immediately**. There is no Save button.

· Each row also has Copy and Paste buttons. Copy puts that trait's tag set on the clipboard; Paste supports **click-and-drag vertically** to apply it to a whole run of traits.

· All degrees of one trait share a single tag set (Optimist +1 and +2 are not tagged separately).

> You may also untick built-in tags. That is your personal reading of the trait and affects only your own save's filtering and display; the next index rebuild will not add it back.

---

## ◆ Three Common Misconceptions

**❌ Tags change a trait's spawn chance.**

No. Spawn chance is governed by the [rarity tier](ch2_rarity) and the refresh-rate multipliers in the options. Tags take no part in random draws — with the single exception of the Experience growth-moment filter above.

**❌ Traits sharing a tag conflict with each other.**

No. Tags exist for classification and filtering. Conflicts come from each trait's own `conflictingTraits` and have nothing to do with tags.

**❌ Tags are hard-coded in XML and untouchable by players.**

Built-in assignments are authored, but you can untick or add to them; custom tags are entirely yours. What you see in the list is the merge of both layers.

---

## ◆ Related Pages

· [Rarity quick table](ch2_rarity) — tags say "what it does", rarity says "how strong"
· [Mechanics library explained](ch3_tags) — the green in-description tags, a different system
· [Common glossary](ch3_common)
· [How to obtain traits](ch5_howto)
