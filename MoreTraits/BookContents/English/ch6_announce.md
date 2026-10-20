# Update Announcements · v2.6

---

## ◆ Version Overview

| Item | Content |
| :--- | :--- |
| Version | v2.6 |
| Game version | RimWorld 1.6+ |
| Core dependency | Biotech |
| Other DLC | Optional; integration content is enabled as needed |

> This page lists the **full update content of the current version, v2.6**. It covers every change from v2.0 onward that is still in effect; entries that later versions superseded are no longer repeated.

---

## ◆ ⚠ Before You Update

· This update touches some items and trait states, which will cause a **one-off error on save load**. This is expected - nothing to worry about. If a problem persists, please report it.

· If the update has a wrong effect on some counter or value, you can try to compensate for it through the console or similar means. Apologies for the inconvenience.

---

## ◆ Tweaks and Adjustments

### ① Trait Adjustments

· The "**Social Butterfly**" trait's visitor-attracting effect now has a **point limit**, so it no longer draws in visitors without bound.

· The "**Butterfingers**" trait's effect **will not exceed the original building's consumption**.

· The "**Ancient Bloodline**" trait has been reworked: it now **counts nearby enemies** to raise its power.

· The "**Plaguebringer**" trait has been toned down: both the **chance to apply a stacking state** and the **severity gained** per attack are lower.

· The "**Adventurer**" trait's effect is now **calculated independently**, so it no longer interferes with other effects.

· The "**Deathloop**" trait's effect is now handled through the **death effect manager** instead of separate code. This means **it no longer triggers when the corpse has been destroyed**.

· A number of trait values and skills have been adjusted, such as the fire rate of the "**Quickdraw**" trait, plus some traits having a skill disabled or improved.

· The **Mechanitor Bond** effect has been strengthened.

### ② Systems and Features

· **Bio Generator / Bio Battery** can now run on **prisoners**, and a pawn inside **no longer shows a portrait**.

· **Tech tree research tiers reworked**: instead of everything sitting at ultimate tech, research now carries tech tags suited to different eras, unlocking step by step from the industrial era onward (Cryptosleep research is still required).

· **New small branches on the research page**, strengthening existing features.

· **Improved caching** for a better play experience and smoother performance.

· **Trait sorting keys** now support **4 modes** with fully **automatic sorting**: once you set your sorting rule, display order and physical order are synced to it automatically, with no more clicking through one entry at a time.

· **Modular "linked unlock" tags** have been implemented (leaving room for more DLC or mod integrations later), and this UI component **can be hidden in the settings**.

· **Critical hits** now pop up the text "Critical! xx (damage number)".

· **A more rigorous and clearer category list.**

### ③ Items and Recipes

· Some items now **cost more to craft**, along with recipe optimisation and price adjustments.

· The **modification-data extraction recipe page** now tells you how much data each recipe yields.

· **Bio Generator / Bio Battery / Industrial Nutrient Tank** now **need no interaction spot** - they can be operated or entered from any direction.

· When the "**Offering**", "**Promotion**" and "**Ritual**" effects trigger and grant an item, they now raise a **message you can click to inspect that item**.

---

## ◆ New Content

· **A full usable set of English text has been produced with AI assistance**, so English-speaking players can now read the mod's content in game (see the note in [A Word from the Author](ch1_author)).

· **Several dozen new traits with entirely new mechanics**, including wading cost, terrain cost, death fission, range evaluation, mechanitor-owner buffs, need expansion and more.

· **A new Trait Monitor Console**: interact through its UI to learn the trait details of enemies, allies and colonists on the map, with click-to-jump and hotkey support. It also supports **searching, filtering traits and flagging characters** in the list.

· **A new orbital trader** that sells this mod's items exclusively at a high price (**x2**).

· **More special items added to the Trait Data Trade Station.**

· **More quests that can grant traits.**

· **A new support channel in the manual's feedback section**: if you would like to sponsor this mod's development, you can buy the author a coffee (see [Authors and Feedback](ch7_authors)).

---

## ◆ Fixes

· Crashes caused by **UI rendering** in some cases.

· The **Four-Season Traveller** trait failing to grant mood correctly.

· **Traits gained from events** failing to handle attached states, skills, skill levels and passions correctly.

· A secondary page crash in the **bio-reactor** caused by other crashes.

---

## ◆ Carried-Over Updates (Still In Effect)

The following entries come from v2.0 and are **still in effect in v2.6**, so they are kept here for reference:

### Dependencies and Compatibility

· **The forced dependencies on the Ideology and Royalty DLC have been removed.** This mod now **requires only the Biotech DLC**. You can leave those two DLC out when starting a new save, but **removing them from an existing save is not recommended**, to avoid data problems.

· More thorough null checks have been added to **attack mode management**, improving compatibility with these third-party mods: RunAndGun, VEF laser weapons, Glitterworld (闪耀世界).

· **Special markers** have been added to all DLC integration traits. This also means that without the corresponding DLC, those traits will not appear in game.

### Traits and Recipes

· The **strength** of a good number of traits has been adjusted to suit the imbalance that new effects could introduce. Even for high-tier traits, adjustments were kept **as non-numerical as possible** - balanced through changes in mechanics rather than simply moving numbers around.

· The "**Trait Purifier**" recipe has been adjusted: nutrient paste x50 → luciferium x1.

· The "**Atheist**" trait now **ignores clothing worn by the dead** (no more mood penalty for wearing a dead person's clothes).

· A **toggle** has been added for the crafting info tooltip on the "**Peerless Craftsmanship**" / "**Grand Design**" traits, which you can show or hide yourself in the mod settings.

### UI and Performance

· Performance logic for some **timer-based traits** has been optimised, easing stutter to some degree.

· **Hover tooltips** have been added to some options on the mod settings page, so hovering the mouse shows an explanation.

· The UI unit for the **shield system** has been unified to "s" rather than "m".

> The full v2.0 announcement has been merged into the sections above and is no longer kept separately.

---

## ◆ Compatibility Notes

**On DLC dependencies:**

This mod **requires only the Biotech DLC**. Royalty, Ideology, Anomaly and Odyssey are all **optional**.

But note:

· **Do not remove those DLC from an existing save** - related trait data already generated in that game may not be handled correctly

· If you do not load a given DLC, its integration traits will not appear in game (neither by natural generation nor in trait pools)

· Traits forced in through tools such as Character Editor may not work properly

> For what happens without a given DLC, and for how DLC-exclusive traits are marked (♚ / ✝ / ☣ / ◉ / ✦), see [DLC integration status](ch1_status).

---

## ◆ Related Pages

· [DLC integration status](ch1_status)
· [Royalty term details](ch3_royalty)
· [Ideology term details](ch3_ideology)
· [Anomaly term details](ch3_anomaly)
· [Odyssey term details](ch3_odyssey)
· [Authors and Feedback](ch7_authors)
