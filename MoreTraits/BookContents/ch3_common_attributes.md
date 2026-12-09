# 新增属性

---

## ◆ 概述

本模组引入了一系列以 `QING_` 为前缀的自定义属性，用于覆盖原版属性体系无法表达的机制维度。这些属性被广泛用于特性、状态效果和基因系统中，构成模组核心数值框架的基础。

> 除非特别标注，以下属性默认值为 **1.0**（倍率型）或 **0**（偏移 / 几率型），实际生效值 = 基础值 × 倍率。
> 护盾能量与跳跃距离另配「偏移」属性，二者叠加计算：**最终值 = 基础值 × 倍率 + 偏移**。

---

## ◆ 一览表

| 属性标识 | 名称 | 默认值 | 分类 |
| :--- | :--- | :---: | :--- |
| QING_WeaponRangeFactor | 射程倍率 | 1.0 | 战斗 |
| QING_RangeWeaponArmorPenetrationFactor | 远程穿甲倍率 | 1.0 | 战斗 |
| QING_MeleeWeaponArmorPenetrationFactor | 近战穿甲倍率 | 1.0 | 战斗 |
| QING_RangedWeaponDamageFactor | 远程武器伤害倍率 | 1.0 | 战斗 |
| QING_RangeCriticalChance | 远程暴击几率 | 0 | 战斗 |
| QING_MeleeStunChance | 近战击晕几率 | 0 | 战斗 |
| QING_RangeDodgeChance | 子弹闪避几率 | 0 | 战斗 |
| QING_BreachDamageFactor | 建筑伤害乘数 | 1.0 | 战斗 |
| QING_EntityDamageFactor | 实体伤害乘数 | 1.0 | 战斗 |
| QING_MechanoidDamageFactor | 机械体伤害乘数 | 1.0 | 战斗 |
| QING_MeleeCooldownFactor | 近战冷却倍率 | 1.0 | 战斗 |
| QING_ShieldEnergyMaxFactor | 护盾能量倍率 | 1.0 | 战斗 |
| QING_ShieldEnergyMaxOffset | 护盾能量偏移 | 0 | 战斗 |
| QING_JumpRangeFactor | 跳跃距离倍率 | 1.0 | 战斗 |
| QING_JumpRangeOffset | 跳跃距离偏移 | 0 | 战斗 |
| QING_BodyPartMaxHealthFactor | 部位血量乘数 | 1.0 | 生存 |
| QING_SkillForgetRateFactor | 技能遗忘速率 | 1.0 | 工作 |
| QING_CarryingCapacityFactor | 负重倍率 | 1.0 | 工作 |
| QING_PsyfocusCostFactor | 灵能消耗倍率 | 1.0 | 灵能 |

---

## ◆ 战斗属性

### 射程倍率 `QING_WeaponRangeFactor`

影响所有远程武器的有效射程。**> 1 增加射程，< 1 缩短射程。**

射程倍率越高，武器的有效打击距离越远——在阵地战、狙击战术或防线拉扯中具有重要的战术价值。该属性先于其他射程修正（如瞄准镜、地形遮挡）生效。

---

### 远程/近战穿甲倍率 `QING_RangeWeaponArmorPenetrationFactor` / `QING_MeleeWeaponArmorPenetrationFactor`

分别影响远程与近战武器对护甲的穿透能力。**> 1 提升穿甲，< 1 降低穿甲。**

穿甲倍率与目标护甲值进行对抗计算——数值越高，越能穿透重型护甲造成有效伤害。在面对动力装甲或天生高护甲的目标时，穿甲倍率往往是决定伤害效率的关键变量。

---

### 远程武器伤害倍率 `QING_RangedWeaponDamageFactor`

影响所有远程攻击的基础伤害。**> 1 增加伤害，< 1 减少伤害。**

与穿甲倍率不同，伤害倍率直接作用于最终伤害数值，但仍受目标护甲减伤影响。**与穿甲倍率协同生效**，共同决定远程输出的实际效率。

---

### 远程暴击几率 `QING_RangeCriticalChance`

影响远程攻击触发暴击的概率。**默认 0（不暴击），值越大暴击率越高。**

暴击造成 **1.5 倍伤害**，且有较高概率摧毁目标肢体。计算方式为：基础暴击率 × 该属性值。

---

### 近战击晕几率 `QING_MeleeStunChance`

影响近战攻击击晕目标的概率。**默认 0（不击晕），值越大击晕率越高。**

被击晕的单位会暂时失去行动能力，创造宝贵的压制窗口。可与武器自带的击晕效果叠加。

---

### 子弹闪避几率 `QING_RangeDodgeChance`

影响角色闪避远程投射物（子弹、能量束、投掷物等）的概率。**默认 0（不闪避），值越大闪避率越高。**

闪避成功时该次攻击完全无效。与护甲减伤、掩体遮蔽等防御手段**独立计算**，是额外的生存路径。

---

### 建筑伤害乘数 `QING_BreachDamageFactor`

对建筑、墙壁、门、沙袋等结构的伤害倍率。**> 1 增加拆家伤害，< 1 减少。**

攻坚突袭、拆除工事或快速开辟通道时，高建筑伤害可显著缩短作战时间。

---

### 实体伤害乘数 `QING_EntityDamageFactor`

对异象实体（金属怪形、蹒跚者等）的伤害倍率。**> 1 增加对实体的伤害。**

与常规武器伤害独立计算，是**专门针对异象（Anomaly）DLC 威胁**的对抗属性。

---

### 机械体伤害乘数 `QING_MechanoidDamageFactor`

对机械族单位（蝰蛇、镰刀、蝎蝽等）的伤害倍率。**> 1 增加对机械体的伤害。**

与实体伤害乘数形成平行的"特定目标增伤"体系。

---

### 近战冷却倍率 `QING_MeleeCooldownFactor`

影响近战攻击的冷却时间。**< 1 攻击更快（攻速提升），> 1 攻击更慢（攻速降低）。**

> 该属性为 `alwaysHide`，始终不在属性面板中显示，仅通过代码与提示文本体现。

---

### 护盾能量倍率 / 偏移 `QING_ShieldEnergyMaxFactor` / `QING_ShieldEnergyMaxOffset`

影响能量护盾的最大能量上限，通常由穿戴者特性提供。**倍率 > 1 与正偏移都能提升护盾耐久，偏移为 0 时不产生影响。**

两项属性成对使用，叠加计算：**护盾最大能量 = 基础值 × 倍率 + 偏移**（原版能量护盾的基础值取 `EnergyShieldEnergyMax`，本模组护盾取护盾配置中的 `energyMax`）。倍率适合按比例放大（如 +50%），偏移适合给固定点数额外容量；二者可以同时生效，不会互相覆盖。

---

### 跳跃距离倍率 / 偏移 `QING_JumpRangeFactor` / `QING_JumpRangeOffset`

影响跳跃类能力（跳跃背包的 `Verb_Jump`、灵能跳跃的 `Verb_CastAbilityJump`）的最大跳跃距离。**倍率 > 1 或正偏移都能跳得更远。**

叠加计算：**跳跃距离 = 基础值（原版 `JumpRange`）× 倍率 + 偏移**。倍率单位为倍数，偏移单位为格（支持一位小数）；同时生效时先乘后加。

---

## ◆ 生存属性

### 部位血量乘数 `QING_BodyPartMaxHealthFactor`

所有身体部位（头部、躯干、四肢、器官等）最大生命值的倍率。**> 1 部位更耐打，< 1 部位更脆弱。**

数值提升时，殖民者的各个部位更难被摧毁——同等伤害下更不容易断肢或失去关键器官，对抗高爆发伤害时有显著生存收益。

---

## ◆ 工作属性

### 技能遗忘速率 `QING_SkillForgetRateFactor`

影响技能等级随时间的自然下降速度。**> 1 遗忘加快，< 1 遗忘减慢，= 0 永不遗忘。**

该属性与全局学习系数（`GlobalLearningFactor`）不同：前者影响"遗忘"，后者影响"习得"。

---

### 负重倍率 `QING_CarryingCapacityFactor`

影响殖民者总负重上限。**> 1 携带更多，< 1 携带更少。**

数值越高，单次搬运量越大——在物资运输与战利品回收时具有明显优势。

---

## ◆ 灵能属性

### 灵能消耗倍率 `QING_PsyfocusCostFactor`

影响施放灵能能力时消耗的聚焦（Psyfocus）倍率。**< 1 更省聚焦，> 1 消耗更快，= 0 时施放不消耗聚焦。**

取值范围 0 ~ 10，默认 1.0。它只作用于「聚焦消耗」，不影响神经热（Neural Heat）的积累速度，因此与降低神经热的基因、特性互不冲突。

---

## ◆ 相关页面

- [通用词条索引](ch3_common)
- [机制库详解](ch3_tags)
- [特性图鉴](ch2_traits)
