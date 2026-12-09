---
name: add-a-trait
description: 在「青的更多特性2」里新增或修改一个特性（Trait/TraitDef）的标准流程：写进 1.7 的哪个文件、TraitDef 的真实字段写法（本项目实测样例）、新增 TraitDef 要走的六步同步（Def 本体 + 英文翻译 + 可能的 C# 类 + 稀有度定档 + 分类标签 + 心情线）、以及必须避开的冲突（defName 前缀、conflictingTraits 双向性、Abstract 模板）。当任务是「加一个特性/特质」「改某个 TraitDef」「这个特性怎么实现」「新特性还差什么」时使用。
---

# 加一个特性：标准流程

## 0. 先确认三件事

1. **要不要新 defName？** 项目里 defName 一律 `QING_` 前缀（`QING_GBZY`、`QING_JPLJ`、`QING_MQRC`…）。新特性取一个不重复的四字母或拼音缩写，先去现有 Def 里搜一遍确认没被占用。
2. **只改数值还是改结构？** 只改数值/文案 = 纯 XML；要加新的行为（例如新 stat、新工作类型交互、运行时逻辑）= 还要动 C#，见 `harmony-patch` / `rimworld-mod-101` 的分层表。
3. **是不是模板（Abstract）？** 如果你写的是被其他 Def `ParentName` 继承的模板，**不要**给它 `<defName>`（有 defName 的子节点才会被当独立 Def，模板用 `Name="..." Abstract="True"`），否则会被当成真特性加载。

## 1. 落点

- 主写法：`MoreTraits\1.7\Defs\TraitDefs\` 下按主题分文件（现有：`Qing_Traits_B.xml`、`Qing_Traits_SSR.xml`，DLC 专属的放 `TraitDefs\Royalty\`、`TraitDefs\Anomaly\` 这类子目录）。
- **绝不要写进 `MoreTraits\1.6\`**，那是冻结分支。
- 文件编码 UTF-8 **不带 BOM**（BOM 只给 `Languages\` 下的语言文件，见 `build-and-deploy`）。

## 2. TraitDef 的真实骨架（实测自 `Qing_Traits_B.xml`）

```xml
<TraitDef>
  <defName>QING_XXXX</defName>
  <degreeDatas>
    <li>
      <label>中文标签</label>
      <description>{PAWN_nameDef}的……{PAWN_possessive}……{PAWN_pronoun}……</description>
      <statFactors>                          <!-- 乘算（百分比直觉：0.1 = 降到 10%） -->
        <LearningRateFactor>0.1</LearningRateFactor>
        <MentalBreakThreshold>1.5</MentalBreakThreshold>
      </statFactors>
      <statOffsets>                          <!-- 加算 -->
        <WorkSpeedGlobal>1.0</WorkSpeedGlobal>
      </statOffsets>
      <skillGains>                           <!-- 特性自带技能加成 -->
        <Shooting>2</Shooting>
        <Melee>2</Melee>
        <!-- … 12 项 -->
      </skillGains>
    </li>
  </degreeDatas>
  <requiredWorkTags>
    <li>AllWork</li>
  </requiredWorkTags>
  <conflictingTraits>
    <li>QING_MQRC</li>
  </conflictingTraits>
</TraitDef>
```

要点：
- `description` 里用 RimWorld 的占位符 `{PAWN_nameDef}` / `{PAWN_possessive}` / `{PAWN_pronoun}`，不要写死"他/她"。
- `degreeDatas` 可以有多个 `<li>`（程度分级）；**只有一个 `<li>` 时也不会丢**——但注意 `tools\Export-DefInjections.ps1` 的历史坑就是"单 `<li>` 列表"（见 `translation-pipeline`）。
- 本项目的 trait 文案风格是按主人既有的中二腔调写的，改文案时先读同文件相邻条目的语气，不要突然变成说明书。

## 3. 六步同步（漏一处就白干）

前三步让特性「能跑」，后三步让特性「在对的位置上」。后三步的判定标准见 `trait-balance`。

| # | 步骤 | 位置 | 检查 |
|---|---|---|---|
| ① | Def 本体 | `MoreTraits\1.7\Defs\TraitDefs\*.xml` | defName 唯一、XML 无 BOM |
| ② | 英文翻译 | `MoreTraits\Languages\English\DefInjected\TraitDefs\*.xml` | 跑 `tools\Export-DefInjections.ps1` 铺键，再用 `Apply-Translations.ps1` 回填（见 `translation-pipeline`） |
| ③ | C# 类（仅当需要新行为） | `source\3 TraitSystem\` 或 `source\4 ContentDefs\` | 别忘了把新 `.cs` 写进 `source\QING_Traits.csproj` 的 `<Compile Include>` |
| ④ | **稀有度定档** | `MoreTraits\1.7\Defs\TraitRarity\Qing_TraitRarity.xml` 对应档位 | 机制优先四问定档；**只走表或只挂扩展，别双写** |
| ⑤ | **分类标签** | `MoreTraits\1.7\Defs\TraitPool\Qing_TraitTagDefs.xml` | 至少 1 个、建议 1~3 个；工业/阅历必须显式过一遍 |
| ⑥ | **心情线**（按情绪指向，非必填） | `MoreTraits\1.7\Defs\ThoughtDefs\*.xml` | 写了就用 `requiredTraits` 挂回特性，并守 3~8 的心情预算 |

三件事漏掉**不会报错**，只会让特性安静地变成白色、没标签、没心情——所以当成流程一环，别靠灵感。

## 4. 自检清单（交付前逐条过）

- defName 不在项目里重复（`grep` 整个 `MoreTraits\1.7\Defs`）。
- `conflictingTraits` 是否**双向**：A 写了排 B，B 也该写排 A，否则游戏里能刷出两个互斥特性。
- 引用了 DLC 内容？→ 必须做条件化（`About.xml` 里 Biotech 之外的 DLC 都不是硬依赖）。
- 新增/改动的文件不需要额外登记（Defs 是目录扫描），但**`.cs` 必须登记**。
- **稀有度已定档**（表里有一行，或特性挂了 `TraitRarityExtension`，二选一）。
- **标签已打**（至少 1 个；依赖科技的加了「工业」，需要人生经历的加了「阅历」）。
- **心情线已判定**（该写的写了，不该写的明确写下「纯能力型，不需要」）。
- 最后跑 `powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1`，四张表都不该有你新加的特性。
- 改完先编译验证（`preflight-check`），再谈部署。
