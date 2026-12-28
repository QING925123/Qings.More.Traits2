# Mod settings

This document explains in detail what every control does in the Mod Settings screen of "Qing's More Traits 2". How to get there: Main Menu → Options → Mod Settings → Qing's More Traits 2.

---

### Settings Overview

The settings screen has **6 tabs**:
- **General** — global system controls, trait slots, chance system, age brackets and so on
- **Trait Settings** — adjust each trait's chance, colour, price offset and rarity individually
- Open tag management under Traits to edit [tags](ch3_trait_tags).
- **Event Control** — enable or disable the game events this mod adds
- **Other** — notifications, price offset, inheritance, UI display, colour override
- **Notices** — release notes and announcements
- **Author's Note** — the mod author's own notes

---

### 1. General

#### 1.1 Global Configuration

| Control | Type | Description |
|--------|------|------|
| **Debug Log** | Checkbox | When enabled, detailed logic logs are written to the console to help troubleshoot mod conflicts or trait malfunctions. Best left on only when debugging; turn it off for everyday play to reduce the performance cost. |
| **Enable Test Mood** | Checkbox | When enabled, every colonist receives a **+500 mood** test effect. **For development testing only**; off by default. |

#### 1.2 Trait Modification Workbench Settings

| Control | Type | Description |
|--------|------|------|
| **Strip Human Apparel** | Checkbox | Controls whether the trait modification workbench strips apparel when extracting genetic data from human corpses.<br>• Enabled: apparel drops to the ground and can be recovered.<br>• Disabled (default): apparel is destroyed along with the corpse. |

#### 1.3 Trait Slot Settings

| Control | Type | Description |
|--------|------|------|
| **Minimum Trait Count** | Slider (0-10) | How many traits a character has at minimum when generated.<br>Vanilla default is **2**.<br>**Note**: changing this only affects newly generated characters. |
| **Maximum Trait Count** | Slider (1-10) | How many traits a character has at most when generated.<br>Vanilla default is **3**.<br>**Note**: the maximum adjusts automatically so it never falls below the minimum. |

> **⚠ Exemption rules (the following characters are unaffected by the trait slot system)**
>
> This mod's trait slot fixer detects and **skips entirely** the following characters, leaving their vanilla trait count untouched:
>
> **① Characters with forced traits** (detected via `HasForcedTraits`):
>   - Characters whose `PawnKindDef` defines `forcedTraits` (faction leaders, special NPCs)
>   - Characters whose childhood/adulthood backstory (`BackstoryDef`) defines `forcedTraits`
>   - Characters whose genes (Xenotype/genes) define `forcedTraits` (Biotech DLC)
>
> **② Non-ordinary human characters** (detected via `IsNormalPawn`):
>   - Non-human races (`pawn.def.defName != "Human"`)
>   - Characters who already have **more than 4 traits** (vanilla generation was already irregular)
>   - Characters flagged by a special `PawnKindDef` (defName containing `LBD_`, `Miraboreasu`, `Special`, `Unique`, `Quest`, `Boss` and so on)
>   - Characters flagged by a special backstory (defName containing `LBD_`, `Miraboreasu` and so on)
>
> **③ Characters in an abnormal state**:
>   - Pawns missing an `ageTracker`
>   - Pawns that are not in a Playing state and do not permit the adult developmental stage
>
> **In addition, the following trait types count as "special traits"; they are not suppressed by the slot count and are kept preferentially**:
>   - **Gene-sourced traits** (`trait.sourceGene != null`, forced by a Biotech gene)
>   - **Sexuality traits** (Gay, Bisexual, Asexual, Straight, HeteroAce, HomoAce, BiAce, Faithful, Philanderer)
>   - **Backstory-forced traits** (granted by a Childhood/Adulthood Backstory's `forcedTraits`)
>
> When the number of special traits exceeds the target slot count, non-gene special traits are removed first (gene traits cannot be removed).

#### 1.4 Trait Weight System

| Control | Type | Description |
|--------|------|------|
| **Enable Trait Weight System** | Checkbox | When enabled, a character's trait count at generation is decided by a probability distribution rather than fixed minimum and maximum values.<br>When disabled, only the trait slot minimum and maximum apply. |
| **Probability distribution sliders** | Slider (0-100%) | Set the appearance probability for each possible trait count (from minimum to maximum) individually.<br>For example, with a minimum of 2 and a maximum of 5, you can set the chance of generating 2/3/4/5 traits separately. |
| **Total Probability** | Display | Shows the sum of all current probability values.<br>• Green: the total is about 100%<br>• Yellow: the total is below 100%<br>• Red: the total exceeds 100% (clicking "Normalize" is recommended) |
| **Normalize Probabilities** | Button | Automatically scales the current distribution proportionally so the total comes to 100%. |
| **Reset Weights to Default** | Button | Restores every probability to its default value. |

> **⚠ Notes on the chance system's special logic**
>
> How the chance system actually behaves depends on the age bracket and on which DLC are loaded:
>
> **① Without the Biotech DLC**: every character uses the adult trait slot minimum/maximum (`minTraitSlots`/`maxTraitSlots`) and the weight system.
>
> **② With the Biotech DLC, handled by age bracket**:
>   - **Babies (< 1 year)**: if "Baby Trait Management" is off → returns 0 traits (no interference); if on → always generates the configured number, **without using the weight system**.
>   - **Children (1-12 years)**: if "Children Trait Management" is off → returns 0 traits (no interference); if on → always generates the configured number, **without using the weight system**.
>   - **Adults (≥ 13 years)**: uses `minTraitSlots`/`maxTraitSlots` and the weight system.
>
> **③ Weight fallback**:
>   - If the weight system is **off** → uses uniform random `Rand.RangeInclusive(min, max)`.
>   - If the weight system is **on but every probability is 0** → falls back to uniform random as well.
>   - The hard ceiling is fixed at **10** traits (`Math.Min(10, max)`).

#### 1.5 Age-Based Trait Settings (requires the Biotech DLC)

| Control | Type | Description |
|--------|------|------|
| **Enable Baby Trait Management (<1 year old)** | Checkbox | When enabled, babies (under 1 year old) generate traits at the configured count instead of the default count. |
| **Baby Trait Count** | Slider (0-5) | Sets the minimum number of traits each baby has at generation. (Shown only while baby management is enabled.) |
| **Enable Children Trait Management (1-12 years old)** | Checkbox | When enabled, children (1-12 years old) generate traits at the configured count. |
| **Children Trait Count** | Slider (0-8) | Sets the minimum number of traits each child has at generation. (Shown only while child management is enabled.) |

> **Note**: once the matching management option is on, babies and children first **have all their vanilla-generated traits cleared**, then regenerate at the configured count. When it is off, the mod does not interfere at all and vanilla behaviour is preserved.

---

### 2. Trait Settings

This is the core page of the mod settings, supporting fine-grained adjustment of every trait.

#### 2.1 Top Filter and Control Bar

| Control | Type | Description |
|--------|------|------|
| **Search box** | Text input | Type a keyword to filter the trait list quickly; searching by name is supported. |
| **Source filter** | Dropdown | Filters traits by the mod they come from; defaults to "All". Expanding it lets you pick a specific mod source. |
| **Currently Enabled** | Display | Shows the number of enabled traits / total traits. |
| **Statistics** | Button | Opens a message box showing how many traits fall into each rarity tier. |
| **Reset All** | Button | Restores every trait's chance, colour, price offset and rarity to their original values. |

#### 2.2 Display Mode Switching

The trait list supports **4 display modes**, only one active at a time:

| Control | Description |
|--------|-------------|
| **Chance mode (default)** | Shows each trait's chance value and lets you adjust the probability and enter numbers directly. |
| **Colour settings** | Switches to colour editing, letting you set a custom colour for each trait. |
| **Price settings** | Switches to price editing, letting you set each trait's market value offset. |
| **Rarity settings** | Switches to rarity editing, letting you assign a rarity tier to each trait. |

#### 2.3 Filter Checkboxes

| Control | Type | Description |
|--------|------|------|
| **Show Enabled Only** | Checkbox | Shows only currently enabled traits (chance > 0). |
| **Show Disabled Only** | Checkbox | Shows only currently disabled traits (chance = 0). |

#### 2.4 Sort Modes

| Control | Description |
|--------|-------------|
| **Fixed** | Sorts by chance from high to low; the order does not change as you adjust things. If you need to make a lot of adjustments, this is the mode I recommend. |
| **Refresh Rate** | Sorts by how often the trait appears in game. |
| **Level** | Sorts by the trait's rarity tier. |
| **Value** | Sorts by the trait's market value offset. |

#### 2.5 Per-Row Controls

In the trait list, each row represents one tier of one trait. Every row contains the following controls:

##### Columns in chance mode

| Control | Type | Description |
|--------|------|-------------|
| **Enable checkbox** | Checkbox | Checked = the trait is enabled (chance > 0); unchecked = disabled (chance = 0). **Click and drag to select in bulk**. |
| **Trait name** | Display | The trait's display name. |
| **Source** | Display | The name of the mod the trait belongs to. |
| **Chance bar** | Visual bar | A colour bar showing the current chance at a glance:<br>• Sky blue = standard chance<br>• Violet = higher chance<br>• Gold = very high chance |
| **Value input box** | Text input | Enter a chance value by hand.<br>• 0 = disabled<br>• 0.01 = very low chance<br>• 0.1 = low chance<br>• 0.5 = medium chance<br>• 1.0 = standard chance<br>• 2.0+ = high chance |
| **Adjust slider** | Slider (0-100) | Drag the slider to adjust the chance percentage. |
| **Copy button** | Button | Copies the current chance value to the clipboard. |
| **Reset button** | Button | Restores this trait's chance to its original value. **Click and drag to reset in bulk**. |

##### Columns in colour mode

| Control | Type | Description |
|--------|------|-------------|
| **Enable checkbox** | Checkbox | As above. |
| **Trait name** | Display | The trait's display name (shown in the colour once one is applied). |
| **Source** | Display | As above. |
| **Set Color** | Button | Opens the **colour picker dialog**, supporting HSV dragging and RGB entry to adjust the trait name's colour. |
| **Copy color** | Button | Copies the colour-tagged trait name to the clipboard (such as `<color=#FF0000>Great Toughness</color>`). |
| **Paste color** | Button | Pastes a colour code from the clipboard. **Click and drag to paste in bulk**. |
| **Reset color** | Button | Restores the trait's default colour. |

##### Columns in price mode

| Control | Type | Description |
|--------|------|-------------|
| **Enable checkbox** | Checkbox | As above. |
| **Trait name** | Display | As above. |
| **Source** | Display | As above. |
| **Price offset box** | Text input | Sets this trait's `marketValueFactorOffset`. A positive value means characters/equipment with this trait are worth more; a negative value means less. |
| **Copy price** | Button | Copies the current price offset value to the clipboard. |
| **Paste price** | Button | Pastes a price offset value from the clipboard. **Click and drag to paste in bulk**. |
| **Reset price** | Button | Restores this trait's original price offset. |

##### Columns in rarity mode

| Control | Type | Description |
|--------|------|-------------|
| **Enable checkbox** | Checkbox | As above. |
| **Trait name** | Display | As above. |
| **Source** | Display | As above. |
| **Current Rarity** | Display | Shows the trait's current rarity tier (such as N, R, SR, SSR, UR). |
| **Set** | Button | Opens the tier selection dialog to assign a rarity tier to this trait. |
| **Copy/paste rarity** | Button | Copies or pastes the rarity setting. |
| **Reset rarity** | Button | Restores the default rarity tier. |

#### 2.6 Intelligent Retention

- When disabling traits in bulk, the system **automatically retains at least 5 traits** to keep the game stable.
- Trying to disable the very last trait brings up a warning.

---

### 3. Event Control

This page lists every game event (IncidentDef) this mod adds and lets you control whether each is enabled.

| Control | Type | Description |
|--------|------|-------------|
| **Event toggle** | Checkbox | Checked = the event triggers normally in game; unchecked = the event is disabled and will not appear. |
| **Event name** | Display | The event's display name. |
| **Event description** | Display | A short explanation of the event (in small grey text). |

If this mod adds no events at all, the page shows "No events added by this mod found".

---

### 4. Other

#### 4.1 Trait Notification Settings

| Control | Type | Description |
|--------|------|-------------|
| **Disable Trait Notifications** | Checkbox | When enabled, messages from traits no longer appear, including:<br>• Custom health status added messages (customHediffAddedMessage)<br>• Custom skill added messages (customAddedMessage)<br>• Trait holder notification messages (messageText) |
| **Notify on Legendary Craft** | Checkbox | When disabled, no longer shows the legendary quality item messages triggered by:<br>• Grand Design<br>• Peerless Craftsmanship<br>• Craftsman Alliance (Level 3) |

#### 4.2 Trait Price Offset Settings

| Control | Type | Description |
|--------|------|-------------|
| **Disable Trait Price Offset** | Checkbox | When enabled, every trait's `marketValueFactorOffset` is set to **0**, removing price bonuses and penalties.<br>Price offsets can help balance trait strength, but may not suit everyone. |

#### 4.3 Trait Inheritance Settings

| Control | Type | Description |
|--------|------|-------------|
| **Enable Trait Inheritance** | Checkbox | The **master switch**. When enabled, newborns inherit traits from their parents. |
| **Inherited Traits** | Slider (1-5) | Sets how many traits a newborn can inherit from its parents. |
| **Allow Inheritance from Mother** | Checkbox | The newborn can inherit traits from its mother. |
| **Allow Inheritance from Father** | Checkbox | The newborn can inherit traits from its father. |
| **Shared Traits Inherited Guaranteed** | Checkbox | Traits both parents share are always inherited by the baby, and **do not count towards the inherited trait limit**.<br>If both parents have the same trait, one parent's tier is chosen at random. |

> **Note**: at least one of the father or mother must be selected as an inheritance source.

#### 4.4 UI Display Settings

| Control | Type | Description |
|--------|------|-------------|
| **Show Forced Passions** | Checkbox | Shows the passions this trait forces in the trait tooltip. |
| **Show Disabled Work Types** | Checkbox | Shows the work types this trait disables in the trait tooltip. |
| **Show Immune Hediffs** | Checkbox | Shows the health status immunities this trait provides in the trait tooltip. |
| **Show Conflicting Traits** | Checkbox | Shows traits that conflict with this one in the trait tooltip. |
| **Show Skill Decay Rate** | Checkbox | Shows the change to skill decay rate in the trait tooltip. |
| **Show Qingming Storyteller Tab** | Checkbox | Shows the "Qingming Storyteller" tab in the bar at the bottom of the screen. |
| **Show Trait Sort Button** | Checkbox | Shows a sort mode toggle button next to the trait heading in the character screen, supporting automatic sorting and free drag-and-drop sorting. |

#### 4.5 Colour Override Settings

| Control | Type | Description |
|--------|------|-------------|
| **Force Trait Coloring** | Checkbox | When enabled, this mod's trait colour settings **override other mods'** colour settings (such as Trait Rarity Colors).<br>When disabled, other colouring mods' settings apply. |

---

### 5. Notices

View release notes and notices. The manual reads its version from the latest update notice.

### 6. Author’s note

Read the author’s notes and acknowledgements.

---

### Tips

- **Bulk operations**: on the Trait Settings page, hold the left mouse button and **drag** across checkboxes, reset buttons or paste buttons to perform operations in bulk.
- **Pasting colours**: you can copy a colour code (such as `#FF0000`) from outside the game and paste it into a trait's colour setting.
- **Drag-and-drop sorting**: once "Show Trait Sort Button" is enabled in the character screen, you can freely drag to reorder how a character's traits are displayed.
- **Select/deselect all**: clicking the checkbox icon at the top of the list selects or deselects every trait in the current filter results at once (intelligent retention keeps at least 5).

---

*This document is maintained and updated by Qingming*
