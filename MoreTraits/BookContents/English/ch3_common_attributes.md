# New Stats

---

## ◆ Overview

This mod introduces a series of custom stats prefixed with `QING_`, used for the dimensions of mechanics that vanilla's stat system cannot express. These stats are used widely across traits, hediffs and the gene system, forming the foundation of the mod's core numerical framework.

> Unless noted otherwise, the stats below default to **1.0** (multiplicative) or **0** (chance-based); the effective value = base value × multiplier.

---

## ◆ Reference Table

| Stat Identifier | Name | Default | Category |
| :--- | :--- | :---: | :--- |
| QING_WeaponRangeFactor | Weapon Range Multiplier | 1.0 | Combat |
| QING_RangeWeaponArmorPenetrationFactor | Ranged Armour Penetration Multiplier | 1.0 | Combat |
| QING_MeleeWeaponArmorPenetrationFactor | Melee Armour Penetration Multiplier | 1.0 | Combat |
| QING_RangedWeaponDamageFactor | Ranged Weapon Damage Multiplier | 1.0 | Combat |
| QING_RangeCriticalChance | Ranged Critical Hit Chance | 0 | Combat |
| QING_MeleeStunChance | Melee Stun Chance | 0 | Combat |
| QING_RangeDodgeChance | Projectile Dodge Chance | 0 | Combat |
| QING_BreachDamageFactor | Building Damage Multiplier | 1.0 | Combat |
| QING_EntityDamageFactor | Entity Damage Multiplier | 1.0 | Combat |
| QING_MechanoidDamageFactor | Mechanoid Damage Multiplier | 1.0 | Combat |
| QING_MeleeCooldownFactor | Melee Cooldown Multiplier | 1.0 | Combat |
| QING_BodyPartMaxHealthFactor | Body Part HP Multiplier | 1.0 | Survival |
| QING_SkillForgetRateFactor | Skill Forget Rate | 1.0 | Work |
| QING_CarryingCapacityFactor | Carrying Capacity Multiplier | 1.0 | Work |

---

## ◆ Combat Stats

### Weapon Range Multiplier `QING_WeaponRangeFactor`

Affects the effective range of all ranged weapons. **> 1 increases range, < 1 shortens it.**

The higher the multiplier, the further a weapon's effective engagement distance - a stat with real tactical value in defensive lines, sniping tactics and drawn-out firefights. It applies before other range modifiers (such as scopes and terrain cover).

---

### Ranged / Melee Armour Penetration Multiplier `QING_RangeWeaponArmorPenetrationFactor` / `QING_MeleeWeaponArmorPenetrationFactor`

These affect armour penetration for ranged and melee weapons respectively. **> 1 improves penetration, < 1 reduces it.**

The multiplier is compared against the target's armour value - the higher it is, the better it punches through heavy armour to deal effective damage. Against power armour or naturally well-armoured targets, armour penetration is often the deciding variable in damage efficiency.

---

### Ranged Weapon Damage Multiplier `QING_RangedWeaponDamageFactor`

Affects the base damage of all ranged attacks. **> 1 increases damage, < 1 reduces it.**

Unlike armour penetration, this multiplier acts directly on the final damage figure, though it is still subject to the target's armour reduction. **It works in concert with armour penetration**, and the two together determine how effective your ranged output really is.

---

### Ranged Critical Hit Chance `QING_RangeCriticalChance`

Affects the chance for a ranged attack to crit. **Defaults to 0 (no crits); the higher the value, the higher the crit chance.**

A crit deals **1.5× damage** and has a good chance to destroy the target's limb. It is calculated as: base crit chance × this stat's value.

---

### Melee Stun Chance `QING_MeleeStunChance`

Affects the chance for a melee attack to stun its target. **Defaults to 0 (no stun); the higher the value, the higher the stun chance.**

A stunned unit temporarily loses the ability to act, creating a valuable window to press the advantage. It stacks with a weapon's own stun effects.

---

### Projectile Dodge Chance `QING_RangeDodgeChance`

Affects the chance to dodge incoming ranged projectiles (bullets, energy beams, thrown weapons and so on). **Defaults to 0 (no dodging); the higher the value, the higher the dodge chance.**

A successful dodge makes that attack completely miss. It is calculated **independently** of armour reduction, cover and other defences, giving an extra path to survival.

---

### Building Damage Multiplier `QING_BreachDamageFactor`

A damage multiplier against structures - buildings, walls, doors, barricades and so on. **> 1 increases damage to structures, < 1 reduces it.**

When breaching, tearing down fortifications or cutting a fast path through, high building damage can noticeably shorten a fight.

---

### Entity Damage Multiplier `QING_EntityDamageFactor`

A damage multiplier against anomaly entities (metalhorrors, shamblers and so on). **> 1 increases damage to entities.**

It is calculated independently of ordinary weapon damage, making it a stat aimed **specifically at the threats of the Anomaly DLC**.

---

### Mechanoid Damage Multiplier `QING_MechanoidDamageFactor`

A damage multiplier against mechanoid units (scythers, lancers, centipedes and so on). **> 1 increases damage to mechanoids.**

Together with the entity damage multiplier it forms a parallel "bonus damage against a specific target type" system.

---

### Melee Cooldown Multiplier `QING_MeleeCooldownFactor`

Affects the cooldown between melee attacks. **< 1 attacks faster, > 1 attacks slower.**

> This stat is hidden on the panel by default and shown only when it differs from the default value.

---

## ◆ Survival Stats

### Body Part HP Multiplier `QING_BodyPartMaxHealthFactor`

A multiplier on the maximum hit points of every body part (head, torso, limbs, organs and so on). **> 1 makes parts tougher, < 1 makes them more fragile.**

Raising it makes each part harder to destroy - less likely to lose a limb or a key organ from the same amount of damage, which is a real survival gain against high-burst attacks.

---

## ◆ Work Stats

### Skill Forget Rate `QING_SkillForgetRateFactor`

Affects how quickly skill levels decay over time. **> 1 forgets faster, < 1 forgets slower, = 0 never forgets.**

This stat differs from the global learning factor (`GlobalLearningFactor`): the former affects "forgetting", the latter affects "learning".

---

### Carrying Capacity Multiplier `QING_CarryingCapacityFactor`

Affects a colonist's total carrying capacity. **> 1 carries more, < 1 carries less.**

The higher the value, the more can be hauled in one trip - a clear advantage when moving supplies or recovering loot.

---

## ◆ Related Pages

- [Common terms index](ch3_common)
- [Mechanics library explained](ch3_tags)
- [Trait Catalogue](ch2_traits)
