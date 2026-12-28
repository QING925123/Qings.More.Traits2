# How to Obtain Traits

---

## ◆ Methods at a Glance

Common ways to obtain or add traits include the following.

| Method | When to Use It | Needs an External Tool |
| :--- | :--- | :--- |
| **Natural generation** | Everyday play, when you want traits to appear at random | No |
| **Trait Extractor** | Mid-to-late game, to target a specific trait | No (crafted in game) |
| **Character Editor** | Testing, debugging, or freely customising colonists | Yes (requires the Character Editor mod) |
| **Console** | Quick testing, temporary additions | No (RimWorld's built-in dev mode) |
| **Event triggers** | When a colonist lives through a major event (wedding, childbirth, a legendary craft…), pick one of three | No |
| **Items and quest rewards** | Data packs, disks and mutagens use different candidate pools | No |

Sources can use different [pools](pools) and [eligibility checks](fit).
> Event triggers have a page of their own: [Event Triggers: Traits Earned Through Life](ch5_events).

---

## ◆ Natural Generation

Every trait in this mod fully supports vanilla's natural generation logic.

When you create colonists at the start of a game, and in the various events that add people to the colony later on (wanderers joining, refugees seeking shelter, prisoner recruitment and so on), this mod's traits take part in random generation alongside vanilla traits.

For the appearance chance of each tier, see the [Tier Quick Reference](ch2_rarity).

> Natural generation is the most basic way to get traits and needs no extra steps. If you want higher tiers to show up more often, you can adjust the global spawn-rate multiplier in the Mod Settings menu.

---

## ◆ Trait Extractor

The Trait Extractor is a special item that can be crafted in game or bought, used to extract traits from and inject traits into colonists.

**Basic procedure:**

1. Obtain a Trait Extractor (unlock crafting through research, or buy one from a trade caravan)
2. Select the target colonist and use the extractor
3. Depending on the extractor's type, choose "extract an existing trait" or "inject a specified trait"
4. Confirm the operation and wait for the process to finish

**Things to note:**

· Extraction removes one trait from the target and turns it into a storable "trait sample"
· Injection grants a stored trait sample to the target colonist
· Some Rare or Anomalous traits may need several attempts before extraction or injection succeeds

> The Trait Extractor is the main way to manage colonist traits in the mid-to-late game, and suits targeted adjustments without any external tool.

---

## ◆ Character Editor

Character Editor is a third-party mod offering full colonist editing. This mod provides dedicated support for it.

**Supported functions include:**

· Adding or removing any of this mod's traits on a colonist directly through the editor
· When a trait is added, the hediffs it carries are correctly applied in sync, with no extra steps needed
· When a trait is removed, the passions, skill changes and related hediffs it carries are all handled correctly
· The editor's "random trait" function works, and its random trait pool includes every trait in this mod

**Fix notes:**

In earlier versions, some traits added through Character Editor could end up with passions not granted properly, skill changes not taking effect, or attached hediffs not syncing. Those problems have been fixed in the current version. If you still run into something similar, check that Character Editor is updated to its latest version.

> Character Editor is the recommended way to customise traits freely, especially when testing combinations or building a specific character. It is the third-party editing tool this mod officially suggests.

---

## ◆ Console (Dev Mode)

Using RimWorld's built-in dev mode, console commands let you add or remove traits quickly.

**Common steps:**

1. Turn on dev mode (Options → Dev mode)
2. Select the target colonist
3. Open the console and enter the relevant command

> The console suits quick testing or temporary debugging. It is not recommended for frequent use in ordinary play, as it erodes the completeness of the experience.

---

## ◆ Compatibility Notes on Other Mods

If another mod provides a way to obtain traits that this mod does not natively offer (for example gaining a trait through an event, quest, item or special interaction), those routes may have compatibility problems with this mod.

**Potential risks:**

· When a trait is added, the hediffs it carries may not be applied correctly
· The passions and skill changes a trait carries may not take effect
· When a trait is removed, the leftover hediffs it carried may not be cleaned up

**What to do:**

If you obtain a trait through another mod and find its effects incomplete, use any of the following to redo it:

· Use the Trait Extractor: extract the trait and then inject it again
· Use Character Editor: remove the trait and then add it again
· Use the console: remove the trait and then add it again

All three routes handle a trait's complete data chain (trait + hediffs + passions + skills) correctly, ensuring the trait takes effect in full.

---

## ◆ Recovery Steps After a Mistake

If during an operation you end up with "the trait is gone but its hediff remains" - for example you deleted a trait directly through the console, but the hediff it granted is still sitting on the colonist's health panel - handle it like this:

**Step one: add the trait back**

Using Character Editor or the console, add the vanished trait back onto that colonist.

**Step two: wait for the hediff to regenerate, or force it**

A trait's hediffs normally generate automatically the moment the trait is added. If they do not, try saving and reloading, or force a hediff refresh through Character Editor.

**Step three: remove the trait properly**

Using the Trait Extractor, Character Editor or the console, remove the trait for real.

The leftover hediffs the trait carried should now be cleaned up correctly along with it. If a leftover hediff still remains, hover over it in game to read its source description, check whether it comes from another mod, and decide how to proceed from there.

---

## ◆ Supported Mods

**Save Our Ship 2 (SOS2)** · With Odyssey and SOS2 enabled, Star-Chaser trait effects and related space mood effects also activate on SOS2 space maps, including inside ship cabins.

---

## ◆ Related Pages

· [Frequently Asked Questions (Q&A)](ch5_qa)
· [Tier Quick Reference](ch2_rarity)
