# 加一个特性：标准流程

新增或修改特性前必读 [trait-writing](../../trait-writing/SKILL.md)。只改数值、关联 Def、C# 行为或文案也要查受影响的特性，按最终实现核对中英介绍。

## 0. 先确认三件事

1. **要不要新 defName？** 项目里 defName 一律 `QING_` 前缀（`QING_GBZY`、`QING_JPLJ`、`QING_MQRC`…）。新特性用中文名的拼音首字母大写作为缩写（如「傲娇」用 `QING_AJ`）。先查 1.7 的现有特性 ID。缩写冲突时保留先占用的 ID，给新特性追加 `_<区分后缀>`，优先用能体现差异的拼音缩写，并检查完整 ID 唯一。
2. **实际行为由谁控制？** 从 Def 追到扩展、工作器和消费位置。新行为先看已有配置能否表达，再按 [工程维护](../../rimworld-engineering/SKILL.md) 选择入口。
3. **是不是模板（Abstract）？** 如果你写的是被其他 Def `ParentName` 继承的模板，**不要**给它 `<defName>`（有 defName 的子节点才会被当独立 Def，模板用 `Name="..." Abstract="True"`），否则会被当成真特性加载。

## 1. 落点

- `MoreTraits\1.7\Defs\TraitDefs\` 下沿用同类主题文件。子目录只组织文件，涉及可选目标时按 [Def 与 XML](../../rimworld-implementation/references/xml.md) 核对引用。
- **绝不要写进 `MoreTraits\1.6\`**，那是冻结分支。
- 文件编码 UTF-8 **不带 BOM**（BOM 只给 `Languages\` 下的语言文件，见 [部署说明](../../build-and-review/references/deploy.md)）。

## 2. TraitDef 字段示例（节选，按实际父模板和项目约定填写）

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
- `degreeDatas` 可以有多个 `<li>`（程度分级）；**只有一个 `<li>` 时也不会丢**——但注意 `tools\Export-DefInjections.ps1` 的历史坑就是"单 `<li>` 列表"（见 [translation-pipeline](../../translation-pipeline/SKILL.md)）。
- 相邻条目只供参考语气。正文、绿字分类和机制依据按 [trait-writing](../../trait-writing/SKILL.md) 执行，旧描述不能作为机制证据。

## 3. 六步同步（漏一处就白干）

前三步让特性「能跑」，后三步让特性「在对的位置上」。后三步的判定标准见 [平衡与登记](balance.md)。

| # | 步骤 | 位置 | 检查 |
|---|---|---|---|
| ① | Def 本体 | `MoreTraits\1.7\Defs\TraitDefs\*.xml` | defName 唯一、XML 无 BOM |
| ② | 英文翻译 | `MoreTraits\Languages\English\DefInjected\TraitDefs\*.xml` | 跑 `tools\Export-DefInjections.ps1` 铺键，再用 `Apply-Translations.ps1` 回填（见 [translation-pipeline](../../translation-pipeline/SKILL.md)） |
| ③ | C# 类（仅当需要新行为） | 专属机制查 `source/05 Features 具体玩法/TraitFeatures 特性专属机制`，公共规则查 `source/03 Traits 特性核心`，其余见 AGENTS.md §6 | 别忘了把新 `.cs` 写进 `source\QING_Traits.csproj` 的 `<Compile Include>` |
| ④ | **稀有度定档** | `MoreTraits\1.7\Defs\TraitRarity\Qing_TraitRarity.xml` 对应档位 | 机制优先四问定档；**只走表或只挂扩展，别双写** |
| ⑤ | **分类标签** | `MoreTraits\1.7\Defs\TraitPool\Qing_TraitTagDefs.xml` | 至少 1 个、建议 1~3 个；工业/阅历必须显式过一遍 |
| ⑥ | **心情线**（按情绪指向，非必填） | `MoreTraits\1.7\Defs\ThoughtDefs\*.xml` | 写了就用 `requiredTraits` 挂回特性，并守 3~8 的心情预算 |

三件事漏掉**不会报错**，只会让特性安静地变成白色、没标签、没心情——所以当成流程一环，别靠灵感。

## 4. 自检清单（交付前逐条过）

- [ ] 逐项完成 [绿字双向核对](../../trait-writing/references/正反案例与自检清单.md)，包括无绿字时的省略理由。未核实项单列，不能勾选通过。

- 在当前加载范围核对同类型 defName 唯一性，跨类型同名时按翻译流程限定目标文件。
- 双向检查 `conflictingTraits`、等级和实际获取入口。按项目约定维护互斥，避免只凭单侧 XML 推断运行结果。
- 普通特性保持独立。确实使用可选内容时核对缺失场景，不按文件名判断加载条件。
- 新增/改动的文件不需要额外登记（Defs 是目录扫描），但**`.cs` 必须登记**。
- **稀有度已定档**（表里有一行，或特性挂了 `TraitRarityExtension`，二选一）。
- **标签已打**（至少 1 个；依赖科技的加了「工业」，需要人生经历的加了「阅历」）。
- **心情线已判定**（该写的写了，不该写的明确写下「纯能力型，不需要」）。
- 按 [平衡与登记](balance.md) 运行登记体检，区分新增遗漏、历史特殊项和合理无心情线。涉及运行状态时按 [trait-audit](../../trait-audit/SKILL.md) 验证获得、抑制、恢复、移除和读档。
- 按 [交付清单](../../build-and-review/references/review.md) 选择验证。纯 XML 做静态核对，涉及工程或 C# 再编译，部署单独确认。
