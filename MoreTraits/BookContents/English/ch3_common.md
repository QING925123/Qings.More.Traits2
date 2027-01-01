# Common Terms

---

## ◆ Terms at a Glance

Below are all the common terms used by this mod, with a brief definition for each:

| Term | Meaning |
| :--- | :--- |
| **"Unique"** | Cannot be copied by a trait copier or neural interface slot, or broadcast by a resonance field generator |
| **"Aura"** | Takes continuous effect on characters within a specified range |
| **"Quest"** | Provides a counting task in the status bar; completing it grants a reward |
| **"Hits"** | Triggers when an effective hit is landed with a melee or ranged attack |
| **"Resonance"** | Triggers when certain conditions are met within the same colony |
| **"Resonance reward"** | The status reward granted after fulfilling a "Resonance" condition |
| **"Light"** | Triggers under lit conditions |
| **"Darkness"** | Triggers under unlit conditions |
| **"Killing"** | Triggers when a specific target is killed |
| **"Death"** | Triggers when the character dies |
| **"Break"** | Triggers only while in a mental break state |
| **"Bond"** | Collect a set number of bond traits to raise the tier and gain extra effects |
| **"Ascension"** | The trait or status evolves into a new form once certain conditions are met |
| **"Minimum damage limit"** | Caps how little damage the character can take |
| **"Max damage per hit"** | Caps how much damage the character can take |
| **"Being hit"** | Triggers when the character takes a certain amount of effective damage from any source |
| **"Immunity"** | Immune to a specified disease, damage type or status effect |

---

## ◆ Terms in Detail

### "Unique"

Trait copiers and neural interface slots cannot copy a Unique trait. Resonance field generators cannot broadcast it. The usual extraction and implantation rules still apply.

Any number of pawns can have the same Unique trait. For example, two colonists with Transcendent each have their own modules and reconstruction history.


### "Aura"

Takes continuous effect on characters within a specified range.

An aura is usually centred on the trait holder and covers a certain radius. Every character in range (friendly, hostile or neutral, depending on how the trait is designed) is affected by it.

An aura's effect may be a bonus (such as higher work efficiency or combat ability) or a penalty (such as lower movement speed or psychic pressure). Unless the trait says otherwise, an aura's range is usually given in cells or as a radius value in the trait description.

> An aura's effect disappears once the trait holder leaves the area or dies.


### "Quest"

This term usually appears in the status bar, presented as a counting task.

The trait grants the colonist a status that shows a progress counter (such as "0/5" or "3/10"). The player must meet specific conditions to advance the count; once the count reaches its target, the task completes and the corresponding reward effect triggers.

What a task asks for varies by trait: it might be killing a certain number of enemies, harvesting a set number of crops, or performing so many social interactions.

> Quest progress can be viewed live in the colonist's status bar. Once a task completes, the corresponding status usually disappears or is replaced by a "completed" status.


### "Hits"

Triggers when an effective hit is landed on a unit with a melee or ranged attack.

"Effective damage" means the attack actually caused a loss of hit points, rather than being fully absorbed by a shield or entirely dodged. The attack that triggers a hit can be a melee weapon, a ranged weapon, an unarmed strike or any other form of damaging attack. The exact criteria vary by trait - read the trait page carefully.

What happens afterwards varies by trait: it might apply an extra status to the target, heal the attacker, or produce some other special effect. Traits of the same kind may stack their effects over multiple hits.


### "Resonance"

Triggers when certain traits are present in the same colony, or when a colonist gains a particular status.

Resonance is a condition-triggered mechanic whose core is "multiple people linked" or "status linked":

· When several colonists in the colony carry traits from the same "resonance group", the resonance effect triggers
· When a colonist gains a particular status, other colonists carrying the matching trait are affected too

> Once a resonance condition is met it usually triggers an effect immediately and may then enter a cooldown. The cooldown length varies by trait.


### "Resonance reward"

A status reward obtained after fulfilling a "Resonance" condition.

A resonance reward is the follow-up stage of "Resonance" - once the resonance condition is met, the characters taking part receive a temporary or permanent status reward. That status usually has a duration, and once it ends the resonance must be triggered again to regain it.

What a resonance reward does varies by resonance type: it might be a stat boost, a mood bonus, or the temporary unlocking of some special ability.


### "Light"

Triggers under lit conditions.

"Lit conditions" usually means the light level of the cell the colonist currently occupies is above a certain threshold (generally above 30%). The exact criteria match the game's own lighting mechanics.

The trigger timing varies by trait: it may trigger the instant the colonist enters a lit area, periodically while continuously in a lit environment, or when performing a particular action under lit conditions.

> Light levels can be produced by artificial light sources.


### "Darkness"

Triggers under unlit conditions.

"Unlit conditions" usually means the light level of the cell the colonist currently occupies is below a certain threshold (generally below 20%). The exact criteria match the game's own lighting mechanics.

The trigger timing varies by trait: it may trigger the instant the colonist enters a dark area, periodically while continuously in a dark environment, or when performing a particular action in the dark.

> Note: "Darkness" and "Light" can both exist on the same trait, each corresponding to a different effect under different conditions.


### "Killing"

Triggers when a specific target is killed.

"Killing" means the trait holder personally lands the final blow that causes the target's death. Which targets count varies by trait: it might be any creature, a specific kind of enemy, a member of a particular faction, and so on.

What happens afterwards varies by trait: it might grant a mood bonus, restore health or energy, trigger an area effect, or produce some other special benefit.

> Kill counts are usually not shared between traits. Some traits may require killing a specific number of targets before their full effect triggers.


### "Death"

Triggers when the character dies.

The trigger moment is the instant the colonist holding the trait has their hit points reduced to zero and formally dies. The trigger effect resolves during that character's death sequence.

Possible effects include: affecting nearby characters (such as a mood hit or area damage), leaving behind an item or status, or triggering a special event related to death.

> Some "Death" effects can be delayed, continuing to take effect for hours after the character dies - releasing poison gas on death, for example.


### "Break"

Triggers only while in a mental break state.

"Break" means the moment a colonist's mental state drops below the break threshold and a mental break triggers. The trigger effect resolves when the break begins.

Possible effects include: changing the type of break, lengthening or shortening its duration, granting a special ability during the break, or imposing an extra cost.

> This term is usually tied to specific break types. Some traits may only take effect on particular break types (such as "insulting spree" or "binge eating").


### "Bond"

Collect a set number of bond traits to raise the tier and gain extra effects.

A bond is a "collect and grow" mechanic:

· When a colonist carries several traits belonging to the same "bond group", the bond tier rises step by step

· As the tier rises, extra bonus effects unlock (such as stat bonuses, special abilities or mood rewards)

· The higher the bond tier, the more bond traits must be collected

> A bond's status is shown in the colonist's status bar. The current tier, collection progress and already-unlocked effects can all be viewed directly.


### "Ascension"

When a pawn meets the conditions in a trait’s description, the trait or the status it grants takes on a new form. The change is permanent. Losing the qualifying conditions later does not restore the original form.

· A new form can change an existing effect, add an ability, or replace the original trait entirely.

· For example, after 30 non-animal kills, “Flawless Shooter” becomes “Blank Trait • Epic”. The pawn loses the original range and damage bonuses.

> To see how many kills remain, hover over “Flawless Shot” in the pawn’s Health tab.


### "Minimum damage limit"

Caps how little damage the character can take.

When the character takes damage, if the calculated result is below the threshold set by the minimum damage limit, that instance of damage is forcibly raised to the threshold. In other words, the minimum damage limit is a "floor" mechanism - however low the attacker's output, the defender takes at least the damage the threshold specifies.

Where it applies varies by trait:
- It may be used to break the "tickle resistance" of heavily armoured units, ensuring that low-damage attacks still pose a real threat
- It may serve as the cost of a negative trait, so the character cannot fully ignore damage from low-intensity attacks
- It may pair with "low damage, high frequency" attacks, guaranteeing a minimum return on every hit

> "Minimum damage limit" and "Max damage per hit" can both exist on the same trait, and together they form the effective range of damage the character receives. During damage resolution, all the usual damage modifiers are applied first, and the result is then clamped by the minimum and maximum limits. If the minimum limit is higher than the maximum limit, the maximum limit takes precedence.


### "Max damage per hit"

Caps how much damage the character can take.

When the character takes damage, if the calculated result is above the threshold set by the maximum damage limit, that instance of damage is forcibly reduced to the threshold. In other words, the maximum damage limit is an "insurance" mechanism - however high the attacker's output, the defender never takes more than the threshold in a single instance.

Where it applies varies by trait:
- It is often used on the defensive traits of tank-type characters, to prevent being killed outright by a high-burst hit
- It may serve as the temporary protection of a particular status (such as "shield" or "guardian")
- It may come with a cooldown or a limit on uses, to stop the effect being over-exploited

> Order of precedence: during damage resolution, all the usual damage modifiers are applied first, then the result is compared against the maximum damage limit and the lower value is taken as final damage. When both limits are present, the maximum limit is applied first to cap the ceiling, then the minimum limit to set the floor, ensuring the final damage lands within the effective range.


### "Being hit"

Triggers when a certain amount of effective damage is taken from any source.

"Effective damage" means the attack actually caused a loss of hit points, rather than being fully absorbed by a shield or entirely dodged. Damage sources include melee and ranged attacks, traps, environmental hazards and so on.

The trigger criteria vary by trait; the most common are:

| Criteria type | Meaning |
| :--- | :--- |
| **Single-hit threshold** | Triggers when one hit reaches a given value, e.g. "takes 5 or more damage in one hit" |
| **Cumulative threshold** | Triggers once the total from several hits reaches a given value, e.g. "after taking 10 damage in total" |
| **No threshold** | Triggers on any effective damage |

What happens afterwards varies by trait: it may counterattack the attacker, grant a shield or damage reduction, restore health, trigger an area effect, and so on.

> "Being hit" is the mirror of "Hits" - the former triggers "when being hit", the latter "when hitting someone". If a trait description gives no specific value, any effective damage triggers it by default.


### "Immunity"

Immune to a specified disease, damage type or status effect.

"Immunity" means the character is completely unaffected by one class of effect: an immune disease never infects the character, an immune damage type causes no loss of hit points, and an immune status never attaches to the character.

What a trait grants immunity to varies; the most common kinds are:

| Immunity type | Meaning |
| :--- | :--- |
| **Disease immunity** | Cannot catch the named disease, e.g. wound infection, flu, lung rot |
| **Status immunity** | Never gains the named status, e.g. blood loss, resurrection sickness, food poisoning |
| **Damage immunity** | Unaffected by the named damage type, e.g. explosive damage |

> "Immunity" versus a damage limit: a damage limit only adjusts the number, the character still takes damage; immunity blocks the effect itself. If one trait lists both an immunity and a damage limit, the two apply independently.


## ◆ Related Pages

· [Mechanics library explained](ch3_tags)
· [DLC-Exclusive Terms](ch3_dlc)
· [Trait Catalogue](ch2_traits)
