---
name: trait-balance
description: 「青的更多特性2」的平衡与登记规范：新增或修改特性时怎么定稀有度档位（机制优先，不靠堆数值）、必须打哪几个分类标签（9 个 TraitTag，工业/阅历有特殊语义）、什么时候才需要配心情线以及心情预算红线、DLC 特性要不要打「解锁于」标。当任务是「这个特性该是几档」「打什么标签」「要不要加心情」「稀有度表怎么填」「ThoughtDef 怎么挂到特性上」「新特性还差什么」时使用。
---

# 特性定档、打标、配心情

写一个新特性，代码能跑只是及格线。让它**出现在正确的位置上**还差三件事：

1. **定档** —— 它是 B 还是 SSR？决定颜色、生成概率、市场价值。
2. **打标** —— 它属于人格还是战斗？决定玩家能不能按池筛选、儿童会不会抽到。
3. **心情线** —— 它该不该让角色产生情绪？决定这个特性是「一张属性表」还是「一个有性格的人」。

三件事都漏掉时，游戏**不会报错**：特性变成白色、没标签、没心情，安静地混在 353 个特性里。所以必须当成流程的一环，不靠灵感。

---

## 一、定档：机制优先

### 判定靠四个问题，数值只做天花板

按顺序问，**命中先问的那条就停**：

| # | 问题 | 命中意味着 |
|---|---|---|
| ① | 它引入了原版没有的**新状态 / 新资源 / 新交互**？ | 至少 **SR** |
| ② | 它改的是**规则**（死亡、时间、地形、敌对、心情下限、工作分配…）而不只是数值？ | 至少 **SSR** |
| ③ | 它的影响面是**殖民地级 / 世界级**，而不只是持有者本人？ | 至少 **SSR** |
| ④ | 它**没有对称代价**却影响很大？ | 降一档，或补一个代价再定 |

### 六档的机制定位

| 档 | 一句话 | 机制特征 | 数值护栏（定性） |
|---|---|---|---|
| **B** | 我比常人更差 | 净负面，或纯代价型；不给正向机制 | 不得带无条件正向加成 |
| **N** | 我更强一点 | 单一作用域的小幅微调，**不与任何系统联动** | 净收益 ≈ 0，最多 1 条条件加成 |
| **R** | 我在某种情况下更强 | 一个明确优势 + **一个前提条件**（条件化就是最早的机制） | 可挂 1 个轻量扩展（心情小线、单条 hediff 条件） |
| **SR** | 我有一件别人没有的东西 | **一个专属机制**：状态机 / 资源 / 主动能力 / 免疫体系，四选一，自带取舍 | 不得同时再叠第二条同型机制 |
| **SSR** | 我改变了这块玩法 | **招牌机制 + 全局影响**，或引入新子系统；建议配一条专属记忆型心情线 | 招牌机制全局唯一，不与其他 SSR 重叠 |
| **UR** | 我改了规则 | **打破原版硬约束**，且必须有代价或限制 | 全 Mod 仅一条 `|baseMoodEffect| > 15` 的特许，只为 UR 保留 |

### 判定示例（项目里的真实尺度）

| 特性形态 | 定档 | 理由 |
|---|---|---|
| 射击 +2、移动速度 −10% | N | 纯数值，无条件，无联动 |
| 夜间全属性 +10%，白天 −10% | R | 出现**条件**（昼夜），但机制仍是数值 |
| 击杀敌人累积「战意」，满层可释放一次范围攻击 | SR | 新资源 + 主动能力，自带取舍 |
| 殖民地范围内所有囚犯的越狱概率归零 | SSR | 影响面是殖民地，且改写「越狱判定」这条规则 |
| 死亡时以 1 HP 复活，一生一次 | UR | 打破「死亡不可逆」这条规则，代价是一次性 |

### 填到哪：三条通路，选一条，别双写

| 通路 | 写法 | 何时用 |
|---|---|---|
| ① `TraitRarityExtension` | 特性自身 `<modExtensions>` 里挂 | 单特性、要精确控制、或该特性**不在**批量表里 |
| ② `TraitRarityListDef` 表 | `MoreTraits\1.7\Defs\TraitRarity\Qing_TraitRarity.xml` 对应档位的 `<traitDefNames>` 里加一行 | 常规做法，**与现状一致**（342 条都在这） |
| ③ `TraitRarityDefaultDef` | 全局兜底，默认 N | 改默认值才动，平时不碰 |

**优先级**：① > ② > ③（`TraitColorLoader.GetTraitRarityType`）。**同一特性同时写 ①②，② 会变成永不被读取的死数据** —— 所以只选一条。

支持 `QING_Foo`（全部等级）与 `QING_Foo:2`（仅第 2 级）两种写法。

> 表的文件头有「总计：N」注释，是手工维护的，**会过期**。填完跑 `tools\Check-TraitRegistry.ps1` 对齐。

---

## 二、打标签：必须做，允许软拦截

### 九个内置标签

| defName | 标签 | 语义 |
|---|---|---|
| `QING_TraitTag_Personality` | 人格 | 塑造性格、情绪与社交倾向 |
| `QING_TraitTag_Combat` | 战斗 | 影响射击、格斗、承伤或战场行为 |
| `QING_TraitTag_Production` | 生产 | 制造、建造、采集、烹饪、研究效率 |
| `QING_TraitTag_Social` | 社交 | 人际观感、社交判定、贸易价格、招募 |
| `QING_TraitTag_Spiritual` | 精神 | 心灵敏感度、冥想、灵能、精神状态 |
| `QING_TraitTag_Survival` | 生存 | 耐温、抗病、抗毒、饱食度、休息效率 |
| `QING_TraitTag_Constitution` | 体质 | 血脉、异种躯体、合成改造、天生构造 |
| `QING_TraitTag_Industrial` | 工业 | 离开电气/机械/化学/基因/义体就立不住 |
| `QING_TraitTag_Experience` | 阅历 | 需要人生经历：职业、头衔、创伤、改造、异象 |

### 两个标签带机制后果，必须显式判定

- **工业**：玩家在部落/中世纪档可以**按这个标签筛选出整批特性，再逐个禁用**（没有一键开关）。所以只要特性依赖科技就能生效，就必须打上——漏打等于让部落档玩家被迫吃科技特性。
- **阅历**：`GrowthMomentTraitFilter` 用这个标签把特性**排除在儿童「成长时刻」抽选项之外**。漏打等于让小孩凭空获得「老兵」「幸存者」这类需要经历的 trait。

判定方式：问两句「离开电气/机械能不能成立」「儿童凭空拥有合不合理」，答案都是「能/合理」才跳过。

### 归属写法：跟现状一致，走表

| 通路 | 现状 | 结论 |
|---|---|---|
| `QING_TraitTagDef.traitDefNames`（批量表） | **346/353 全走这条** | ✅ 新特性也用这条 |
| `TraitPoolTagsExtension`（特性自身 `<tags>`） | XML 里 0 处使用 | ✗ 不要单独引入，除非要按 `:degree` 精确到某一级 |

在 `MoreTraits\1.7\Defs\TraitPool\Qing_TraitTagDefs.xml` 里找到对应标签的 `<traitDefNames>`，加一行 `<li>QING_XXXX</li>`。一个特性可以进多个标签（现存平均 2 个左右）。

**硬规则**：每个特性**至少 1 个标签**，建议 1~3 个；超过 3 个说明它该拆成两个特性。

---

## 三、心情线：按「情绪指向」决定，不按数量摊派

### 该写的信号（命中任一）

性格倾向 · 创伤记忆 · 信仰与精神 · 社交关系 · 异象遭遇 · 对极端环境的感受 · 对某类行为的执着或厌恶。

### 不必写的

纯能力型：战斗技巧、生产速度、体质改造、机械熟练度、纯粹的数值天赋。

### 写法：ThoughtDef + requiredTraits

心情线**不是**改特性，而是**新增一个 ThoughtDef**，用 `requiredTraits` 反向挂到特性上。1.7 实测签名：

```
RimWorld.ThoughtDef.requiredTraits        : List<TraitDef>
RimWorld.ThoughtDef.requiredTraitsDegree  : Int32
```

所以 XML 直接写特性名，不必写 `<def>` 包裹：

```xml
<ThoughtDef ParentName="QING_Base_AlwaysActive">
    <defName>QING_T_SMZZ</defName>
    <requiredTraits>
        <li>QING_SMZZ</li>
    </requiredTraits>
    <!-- 只在第 2 级及以上生效时才写： -->
    <!-- <requiredTraitsDegree>2</requiredTraitsDegree> -->
    <stages>
        <li>
            <label>大自然与我同在</label>
            <description>感受自然之息。</description>
            <baseMoodEffect>5</baseMoodEffect>
        </li>
    </stages>
</ThoughtDef>
```

落点：`MoreTraits\1.7\Defs\ThoughtDefs\`，按「常驻 / 记忆 / 情境 / 社交」分文件（现有 10 个文件）。父模板在 `QING_Thoughts_Abstract.xml`。

### 预算红线（来自 `心情系统扩充计划.md`，那边是活文档，这里只留判定用的硬线）

| 项 | 红线 |
|---|---|
| 单条 `baseMoodEffect` | 常态 **3~8** |
| `|baseMoodEffect| > 15` | 全 Mod 只留给 **UR 的一条招牌** |
| 类型配比 | 记忆型 + 情境型 ≥ 70%，常驻类要克制 |
| `AlwaysActive` 新增 | 每条都算永久增益，一次更新 ≤ 6 条 |
| 已有 defName | **一个字节都不改**（存档兼容） |
| 挂别人家的思绪 | 只 `Append`，不 `Replace` / `Remove` |

### 「倍率」与「加减」是两套东西

- 要**改情绪强度**（这个人的所有心情 ×1.5）→ 用 `ModExtension_TraitMoodModifier`（`mode=Global`）。
- 要**针对某条思绪**（吃人肉带来的快乐 ×3）→ 同上，`mode=PerThought`。
- 要**给这个特性专属的一条情绪**（持有者因某事高兴）→ 写新 `ThoughtDef` + `requiredTraits`。

两者可以叠加，但**先想清楚要的是哪一种**，别为了「有心情」硬塞一个 `Global ×0.9`。

---

## 四、DLC 特性额外一步：打「解锁于」标

DLC 专属特性（Royalty 23 / Ideology 20 / Biotech 23 / Anomaly 20 / Odyssey 19）应挂：

```xml
<li Class="QING_Traits.CompatTagExtension">
    <tagGroup>Biotech</tagGroup>
</li>
```

`TraitCompatTagInjector` 会在游戏启动时把「解锁于：Biotech」追加到 `description` 末尾（受设置开关 `ShowTraitCompatTags` 控制，默认开）。语言键 `QING_CompatTag_*` 中英均已就绪。

> 现状：105 个 DLC 特性**一个都没挂**。属于已知欠账，做新 DLC 特性时顺手补。

---

## 五、三条不要做

1. **不要在 ①② 两条稀有度通路里双写**——扩展赢了，表里的那条永远读不到。
2. **不要为了凑标签而堆标签**——标签是筛选维度，不是装饰。
3. **不要给纯数值特性硬加心情线**——会把心情系统稀释成噪声，也让「这条特性有情绪」失去信号价值。

---

## 六、交付前跑一次

```powershell
powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1
```

输出四张表：未定档 / 未打标 / 无心情线 / 表头计数对不上。只读，不改任何文件；`-Fail` 开关才让「未定档」「未打标」以退出码 1 结束。

---

## 相关

- 特性本身怎么写 → `add-a-trait`
- Def XML / PatchOperation 语法 → `def-xml`
- 交付自检的完整清单 → `preflight-check`
- 心情系统的长期规划 → `心情系统扩充计划.md`（活文档，量化目标以它为准）
