# Biotech · Core Dependency and Integration

---

## ◆ Positioning

Architecturally, this mod runs on top of the framework provided by the Biotech DLC.

Specifically:

· Much of a trait's mechanical logic is built on systems Biotech introduced, and cannot currently be removed

> Without the Biotech DLC loaded, this mod cannot run. That DLC is the only hard dependency.

---

## ◆ Integration Directions

This mod does not add entirely new standalone mechanics on top of Biotech (such as new rituals or independent systems), but it does integrate deeply with all three of the DLC's major systems:

---

### Gene

Some traits in this mod carry the 【Gene】 tag, meaning certain standalone genes may carry that trait, and genes from vanilla or other mods are added normally. Alternatively, some traits can mutate genes and so on. (Genes are not this mod's focus, so the related content is relatively limited.)

---

### Mechanitor

Some traits in this mod relate to a mechanitor's bandwidth, control, and mechs:

· Some traits affect a mechanitor's bandwidth ceiling

· Some traits trigger extra effects under particular conditions (such as while controlling mechs)

· Some traits tie into how mechs perform in combat or at work

> These traits usually carry mechanitor-related trigger conditions or status effects, and are best understood alongside vanilla's mechanitor mechanics.

---

### Reproduction

This mod also integrates with reproduction and inheritance:

· Some traits may produce special effects during pregnancy or childbirth

· Offspring may inherit trait genes from both parents, forming new combinations

> Trait inheritance follows vanilla's gene inheritance rules and adds no extra complexity.

---

## ◆ New Traits

The following traits are exclusive to the Biotech DLC and are available only when it is loaded.

> Note: the entries below are only a summary of core mechanics. For exact values, trigger conditions, status interactions and hidden integration, refer to the actual in-game behaviour.

---

### Poor (B)

- **Fear of Animals** \
  An almost instinctive fear of wildlife; on encountering animals the colonist may panic and attack them.\
  **Notable effects**: a chance to trigger a panic state, disabling all animal-related work.
- **Plague Vessel**\
  Reduced immunity and frequent illness; after several illnesses, gains a random gene.\
  **Notable effects**: gains a random gene after a certain number of illnesses.

---

### Normal (N)

- **A Family Tree in Bloom** \
  A powerful fertility runs in the bloodline, and offspring grow strong like bamboo shoots after rain.\
  **Notable effects**: fertility greatly increased, starts carrying 40 baby food.
- **Withered Bloom** \
  The body is as if struck by frost, forever stripped of the ability to bear new life.\
  **Notable effects**: fertility reduced to zero.
- **Environmentalist** \
  Full of awe and love for nature; the soul resonates on clean land and is corroded by pollution.\
  **Notable effects**: polluted terrain lowers mood, clean terrain raises it; grants Plants and Animals skills.

---

### Rare (R)

- **Blood Thrall** \
  An underdeveloped descendant of the sanguophages; the blood need is weaker but still requires regular topping up.\
  **Notable effects**: consciousness reduced by day and raised by night; melee damage and hemogen gain efficiency increased.
- **Split Control Core** \
  The mech control unit has split into multiple sub-processors, able to drive more mechs at once.\
  **Notable effects**: lowers mech bandwidth but increases the number of control groups; carries the "Mechanitor Network" bond status.
- **Machine Hive Mind** \
  The brain can process several mech data streams in parallel, and the mechs it drives display an eerie coordination.\
  **Notable effects**: raises mech bandwidth and drops control cost to near zero; carries the "Mechanitor Network" bond status.
- **Flesh Servant** \
  Once remade by a gene-smuggling ring into a living vessel for efficient breeding.\
  **Notable effects**: multiple pregnancy (+1 offspring); fertility, immunity speed and healing speed greatly increased, but damage taken increased and the pain shock threshold raised.
- **Cellular Imbalance** \
  An abnormally active metabolism can complete three times an ordinary person's workload, but the body may erupt with cancer at any moment.\
  **Notable effects**: global work speed greatly increased and fatigue rate lowered, but a very high chance of carcinoma.
- **Canned Entity** \
  The brain tissue was fully extracted and remade into a gestalt control hub, driven by a mechanical shell.\
  **Notable effects**: gains projectile dodge; extremely high mech bandwidth, but reduced movement speed, slower mech gestation, increased damage taken, and almost all manual work disabled.
- **Waste-Blooded** \
  Grown up among rubbish heaps and waste pools, with a metabolism reshaped by a harsh environment.\
  **Notable effects**: mood rises on polluted terrain and falls on clean terrain; killing enemies restores food and rest; toxic resistance increased, but movement speed and Melee/Shooting skills reduced.
- **Mutation Breeding Ground** \
  The gene sequence inside is unstable; every so often something random leaks out. Sometimes it's a good thing, sometimes a bad thing - the only certainty is never knowing what tomorrow brings.\
  **Notable effects**: periodically gains a random gene; Medicine skill -6, immunity gain speed -20%.

---

### Epic (SR)

- **Overclocked Core** \
  Sacrificing the number of mechs, all remaining bandwidth is converted into a performance bonus.\
  **Notable effects**: mech bandwidth drops to near zero, but mech work speed greatly increases; unlocks the "Overload" ability; carries the "Mechanitor Network" bond status.
- **Breacher** \
  A master of battlefield demolition tactics, the ace assault trooper in any breach operation.\
  **Notable effects**: deals extremely high melee damage to doors; melee attacks on an already bleeding enemy add a further bleeding effect.

---

### Legendary (SSR)

- **Fortress Protocol** \
  Can activate a hive-like composite shield on mechs, withstanding heavy fire including orbital strikes.\
  **Notable effects**: increases mech ranged shield range and energy, but mech work speed drops greatly; carries the "Mechanitor Network" bond status.
- **Crimson Absolution** \
  Once a sanguophage tyrant feared across the rimworlds, stripped of bloodthirsty power by forced gene recombination.\
  **Notable effects**: no longer requires deathrest after becoming a sanguophage; movement speed and raw-food nutrition efficiency increased, but flammability and damage taken increased.

---

### Anomalous (UR)

- **All-Consuming Corrosion** \
  Has internalised a self-replicating reactive catalytic enzyme, so its attacks inflict a lasting "Acid Erosion" effect.\
  **Notable effects**: each attack has a chance to apply the "Acid Erosion" status, dealing continuous damage and corroding armour; but both melee and ranged weapon damage are reduced.
- **Flesh and Steel as One** \
  Voluntarily underwent systematic replacement surgery, replacing organic limbs considered a "source of malfunction" with precision mechanical devices.\
  **Notable effects**: mech bandwidth, mech work speed, repair speed and gestation speed all greatly increased, but the holder's own global work speed is reduced; carries the "Mechanitor Network" bond status.
- **Gene Sovereign** \
  The gene structure is like unformed clay, shaped at will by intent, yet the holder cannot strengthen themselves through ordinary study.\
  **Notable effects**: global learning factor and skill decay rate reduced to zero; unlocks the "Gene Strip" ability; carries several gene-related statuses. Gains genes through various quest paths and keeps strengthening itself.
- **The Progenitor's Last Heir**\
  The last branch of the progenitor bloodline, carrying all the hope of an endangered race.\
  **Notable effects**: melee attacks drain life (a flat value plus a damage percentage, capped at 25 per hit); if the holder is a sanguophage, each attack grants extra hemogen; also grants Melee and Medicine skill bonuses.
- **Many Machines, One Heart**\
  A deeply machine-integrated individual who drives more mechs to work in concert through self-sacrifice.\
  **Notable effects**: the mechs you control need no energy to run and have double hit points; the trait holder uses energy in place of hunger.

---

That is the full summary of the traits exclusive to the Biotech DLC. For exact values, trigger timings or integration details with other systems, check the trait panel and log messages in game.

---

## ◆ Related Pages

· [Back to DLC integration status](ch1_status)

· [Common terms index](ch3_common)
