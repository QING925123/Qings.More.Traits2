# 条件检测

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　条件一直不成立，或环境变化后仍返回上次结果。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [ConditionCheckContext_条件检测上下文.cs](ConditionCheckContext_条件检测上下文.cs) | 确认调用者传入的 Pawn、伤害信息和附加数据。缺少参数时先回查创建上下文的位置。 |
| [ConditionCheckerBase_条件检测器基类.cs](ConditionCheckerBase_条件检测器基类.cs) | 从 Check 读到 CheckInternal 与 DoCheck。对比 CheckAlreadyFiltered，核对过滤前提、结果缓存键和冷却判断。 |
| [TraitHediffRuntimeInstance_条件检查.cs](../../03%20Traits%20特性核心/Runtime%20运行时状态/TraitHediffRuntimeInstance_条件检查.cs) | 运行时直接调用 checker.Check(context)。沿具体配置方法检查 XML 参数如何进入检查器。 |
| [ConditionCheckerRegistry_条件检测器注册中心.cs](ConditionCheckerRegistry_条件检测器注册中心.cs) | 按 ID 查找时看 RegisterBuiltInCheckers、RegisterAll、GetChecker。按频率执行时看 GetCheckersByFrequency。 |
| [PawnRecentlyDamagedChecker_最近受伤检测器.cs](BuiltinCheckers%20内置检测器/PawnRecentlyDamagedChecker_最近受伤检测器.cs) | 最近受伤例子还会通知伤害计数。检查触发时点与判定读取是否使用同一个角色。 |

## 状态归属

条件结果缓存、触发冷却和具体检测器的历史记录各有清理入口。查 ClearAll、CleanupResultCache 和 CleanupCooldownRecords。

## 生涯记录、健康组合、基因与研究进度

以下 XML 可作为独立 Def 示例。把所需节点放在 1.7 的 Defs 文件中，由特性或动态触发器按 defName 引用。示例使用 EventDriven 供按需查询，冷却设为 0。调用时仍遵守 Def 的角色过滤条件，默认仅限类人。

也可内联配置。特性健康状态扩展使用 conditionCheckers 列表，动态触发器使用 triggerType 为 ConditionChecker 的 conditionCheckerId 或 conditionCheckerIds。填入下列 checkerClass 的值，再把 checkerParameters 放在同级。多个检测器共享参数表时，这四种检测器只读带自身前缀的键，如 PawnRecord.minValue 和 PawnMultiHediff.BionicEye.minCount。需要两套同类型条件时，用不同的独立 Def 名称。

列表用英文逗号分隔，键名和 Def 名区分大小写，数值区间包含两端。组合模式 mode 可选 All（默认）、Any、None 或 AtLeast（另填正整数 atLeast）。None 表示没有任何一项符合。重复目标、缺失 Def、未知参数、空目标或反向区间会使该检测器失败并警告一次。

~~~xml
<Defs>
  <QING_Traits.ConditionCheckers.ConditionCheckerDef>
    <defName>QING_RecordMedic</defName>
    <label>累计治疗他人至少一百次</label>
    <checkerClass>PawnRecord</checkerClass>
    <frequency>EventDriven</frequency>
    <cooldownTicks>0</cooldownTicks>
    <checkerParameters>
      <li><key>recordDef</key><value>TimesTendedOther</value></li>
      <li><key>minValue</key><value>100</value></li>
    </checkerParameters>
  </QING_Traits.ConditionCheckers.ConditionCheckerDef>

  <QING_Traits.ConditionCheckers.ConditionCheckerDef>
    <defName>QING_BionicPair</defName>
    <label>两只仿生眼和至少一条仿生臂</label>
    <checkerClass>PawnMultiHediff</checkerClass>
    <frequency>EventDriven</frequency>
    <cooldownTicks>0</cooldownTicks>
    <checkerParameters>
      <li><key>hediffDef</key><value>BionicEye,BionicArm</value></li>
      <li><key>BionicEye.minCount</key><value>2</value></li>
      <li><key>BionicEye.maxCount</key><value>2</value></li>
      <li><key>BionicArm.minCount</key><value>1</value></li>
    </checkerParameters>
  </QING_Traits.ConditionCheckers.ConditionCheckerDef>

  <QING_Traits.ConditionCheckers.ConditionCheckerDef>
    <defName>QING_ActiveHemogenic</defName>
    <label>血原基因生效</label>
    <checkerClass>PawnGene</checkerClass>
    <frequency>EventDriven</frequency>
    <cooldownTicks>0</cooldownTicks>
    <checkerParameters>
      <li><key>geneDef</key><value>Hemogenic</value></li>
      <li><key>state</key><value>Active</value></li>
    </checkerParameters>
  </QING_Traits.ConditionCheckers.ConditionCheckerDef>

  <QING_Traits.ConditionCheckers.ConditionCheckerDef>
    <defName>QING_IndustrialHalf</defName>
    <label>官方工业时代科技至少完成一半</label>
    <checkerClass>ResearchProgress</checkerClass>
    <frequency>EventDriven</frequency>
    <cooldownTicks>0</cooldownTicks>
    <checkerParameters>
      <li><key>techLevel</key><value>Industrial</value></li>
      <li><key>officialOnly</key><value>true</value></li>
      <li><key>minPercent</key><value>50</value></li>
    </checkerParameters>
  </QING_Traits.ConditionCheckers.ConditionCheckerDef>
</Defs>
~~~

### 参数与统计口径

- PawnRecord 读取角色原版累计值，包含获得特性前的经历。recordDef 接受列表，minValue、maxValue 可按记录覆盖，如 Headshots.minValue。每项至少有一个界限。unit 默认 Ticks，纯时间列表还支持 Hours、Days。原版定期更新记录，达到时间门槛后要等原版写入。
- PawnMultiHediff 按目标名加点指定 minSeverity、maxSeverity，先筛严重度再按实例计数。每项默认至少一个，单填 maxCount 时下限为零，填 0 表示不存在。mode 为 TotalCount 时按所有目标合计，使用不带目标名的 minCount、maxCount。
- PawnGene 的 xenotypeDef 列表命中任一异种即可，geneDef 列表按 mode 判定。source 选 All、Endogene 或 Xenogene，state 选 All、Active、Inactive 或 Overridden，默认都为 All。Inactive 包括因年龄等原因尚未生效的基因。minCount、maxCount 统计来源和状态筛选后的全部基因实例，不限于 geneDef 中的目标。minMetabolism、maxMetabolism、minComplexity、maxComplexity 统计全身未被覆盖的基因。各类条件必须同时满足。
- ResearchProgress 用 researchDef 指定项目列表，默认检查是否完成，minProgress、maxProgress 按单项研究进度百分比判断，可搭配 mode。改用 techLevel 或指定 minCount、maxCount、minPercent、maxPercent 时，按已完成项目数及其占比判断，不能混用单项参数。仅指定时代时默认要求全部完成。百分数范围为 0 至 100。officialOnly 默认 false，开启后包含官方 DLC。exclude 可列出排除项目。分母为筛选后实际加载的项目数，含尚未解锁的项目。单项进度按游戏刻刷新，完成统计在研究完成或重置后按需更新，最多复用 60 刻。

### 回归

运行 `powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Targeted -Probe Conditions`。探针用替身验证实际规则和配置解析，分配统计仅覆盖预热后的规则方法。游戏中仍需检查独立 Def 注册、动态触发器和特性内联参数，以及同刻切档与读档后的表现。

## 群体基因、能力与建筑

这三种检测器沿用上面的独立 Def 和内联入口。多检测器共用参数时给每个键加检测器前缀。以下为动态触发器的条件片段，替换原有条件区，保留原有奖励、间隔与触发策略。

### PawnColonyGene

当前地图除自身以外至少有两名血原基因生效的自由殖民者，且占其他自由殖民者至少一半。

~~~xml
<triggerType>ConditionChecker</triggerType>
<conditionCheckerId>PawnColonyGene</conditionCheckerId>
<checkerParameters>
  <li><key>scope</key><value>CurrentMap</value></li>
  <li><key>excludeSelf</key><value>true</value></li>
  <li><key>geneDef</key><value>Hemogenic</value></li>
  <li><key>state</key><value>Active</value></li>
  <li><key>minCount</key><value>2</value></li>
  <li><key>minPercent</key><value>50</value></li>
</checkerParameters>
~~~

- scope 默认 CurrentMap。HomeMaps 合并全部玩家基地，前两种范围统计已生成的自由殖民者。AllColonists 还包含其他地图、远行队和运输中的自由殖民者。排除任务寄宿者和死亡角色。
- geneDef、xenotypeDef、source、state、mode、atLeast 沿用 PawnGene。minCount、maxCount 是符合条件的人数。minPercent、maxPercent 取 0 到 100，分母为范围内全部自由殖民者，无人时为 0%。minDistinct、maxDistinct 统计匹配者中不同 XenotypeDef 数量，同一 Def 的自定义异种合并。
- sameXenotype 只取与本人异种 Def 相同的匹配者。excludeSelf 同时调整分子、分母及种类数。两项均默认关闭。无数量或比例限制时默认至少匹配一人。

### PawnAbility

角色拥有至少两项等级不低于 3 的灵能。此例依赖 Royalty，未启用时返回失败。

~~~xml
<triggerType>ConditionChecker</triggerType>
<conditionCheckerId>PawnAbility</conditionCheckerId>
<checkerParameters>
  <li><key>source</key><value>All</value></li>
  <li><key>psycastOnly</key><value>true</value></li>
  <li><key>minLevel</key><value>3</value></li>
  <li><key>minCount</key><value>2</value></li>
</checkerParameters>
~~~

source 选 All、Permanent 或 Temporary。Permanent 取原版 abilities 列表，Temporary 取 AllAbilitiesForReading 中不在常驻列表的实例，包括装备与健康状态提供的能力。minLevel、maxLevel 自动启用灵能过滤。minCount、maxCount 统计来源与等级筛选后的全部能力实例。abilityDef 可另外指定逗号分隔的目标，按 mode 匹配，重复实例不会重复命中目标。持有不要求冷却完成。

### ColonyBuilding

所有玩家基地合计至少两座高科技研究台、一座多元分析仪，各自已供电且无故障。

~~~xml
<triggerType>ConditionChecker</triggerType>
<conditionCheckerId>ColonyBuilding</conditionCheckerId>
<checkerParameters>
  <li><key>scope</key><value>HomeMaps</value></li>
  <li><key>buildingDef</key><value>HiTechResearchBench,MultiAnalyzer</value></li>
  <li><key>HiTechResearchBench.minCount</key><value>2</value></li>
  <li><key>MultiAnalyzer.minCount</key><value>1</value></li>
  <li><key>requirePower</key><value>true</value></li>
  <li><key>requireUsable</key><value>true</value></li>
</checkerParameters>
~~~

- scope 选 CurrentMap（默认）或 HomeMaps。playerOnly 默认 true。只计已生成的成品建筑。buildingCategory 使用 ThingCategoryDef 列表，命中任一分类或其子分类即可。与 buildingDef 同时填写时取交集。
- requirePower 要求有耗电组件且供电。requireUsable 检查故障、开关和已有耗电组件的供电状态，不检查燃料、材料、路径、研究设施连接或工作台账单。
- 不带建筑名的 minCount、maxCount 约束总量，minDistinct、maxDistinct 约束不同建筑 Def 数。仅配置总量或种类时，buildingDef 用作候选列表。填写分项数量或 mode 时还要满足分项组合，未单独指定的目标默认至少一个。
- 群体基因与建筑按配置、范围共享快照。名单、基因或建筑列表变动通知对应快照失效，基地范围每刻首次查询核对地图编号。通电、可用状态逐刻刷新。其余统计自采样起满 60 刻重算，绕过通知的变化可能延迟 59 刻。单独回归可用 `-Mode Targeted -Probe Conditions`。

## 个人履历与任务历史

下列三个片段放在 TraitHediffExtension 的 hediffApplications 列表中，分别填入已有的 li 节点，保留原配置的 hediffDef、目标与生效规则。也可沿用前述独立 Def 或动态触发器入口。组合时每个参数键要加检测器名前缀。记录与存档行为见[履历系统](../History%20履历系统/README.md)。

### PawnExploration

本人到访过至少 5 种非基地生态群落、10 张非基地地图。

~~~xml
<showCheckerProgress>true</showCheckerProgress>
<conditionCheckers><li>PawnExploration</li></conditionCheckers>
<checkerParameters>
  <li><key>excludeHome</key><value>true</value></li>
  <li><key>minBiomeCount</key><value>5</value></li>
  <li><key>minMapCount</key><value>10</value></li>
</checkerParameters>
~~~

- minMapCount 按地图编号，minTileCount 按星球层与世界地块编号，minBiomeCount 按主生态群落，minMutatorCount 与 minLandmarkCount 按特殊环境和地标的不同定义计数。口袋地图不计入地块和地标。
- biomeDef、mutatorDef、landmarkDef 支持英文逗号分隔的多个定义名，要求全部到访。requireSpace 要求曾到访太空环境。地标与太空判定需要 Odyssey，使用可选 DLC 定义时在外层配置 MayRequire。
- excludeHome 默认 false。开启后只看到访时未被标为玩家基地的记录。远行队途经地块、没有实际入图的队员不记。

### QuestHistory

殖民地完成至少 10 个任务，成功率至少 80%。

~~~xml
<showCheckerProgress>true</showCheckerProgress>
<conditionCheckers><li>QuestHistory</li></conditionCheckers>
<checkerParameters>
  <li><key>scope</key><value>Colony</value></li>
  <li><key>minSuccess</key><value>10</value></li>
  <li><key>minSuccessRate</key><value>80</value></li>
</checkerParameters>
~~~

- scope 可选 Colony（默认）或 Accepter（原版仍能识别的任务接受者）。questDef 指定 QuestScriptDef 列表，在列表内合并统计。只指定任务类型时默认要求成功一次。
- minSuccess、maxSuccess、minFailure、maxFailure 统计成功和失败次数。minDistinct、maxDistinct 统计成功完成的不同任务类型。minSuccessRate、maxSuccessRate 取 0 到 100，分母为已接受且明确成功或失败的任务数。没有结果时不满足成功率条件。
- includeHidden 默认 false，同时排除 hidden 和 hiddenInUI，包括结算后按原版设定隐藏的任务。进行中、过期、未接受、结果未知的任务始终排除。

### PawnAnimalBond

曾与至少 10 只动物建立羁绊，涉及至少 5 种动物。

~~~xml
<showCheckerProgress>true</showCheckerProgress>
<conditionCheckers><li>PawnAnimalBond</li></conditionCheckers>
<checkerParameters>
  <li><key>history</key><value>true</value></li>
  <li><key>minCount</key><value>10</value></li>
  <li><key>minDistinct</key><value>5</value></li>
</checkerParameters>
~~~

- raceDef 指动物 ThingDef，pawnKindDef 指 PawnKindDef，各自支持逗号分隔的列表，同时指定时取交集。minCount、maxCount 统计动物数量，minDistinct、maxDistinct 按动物 ThingDef 去重。未指定数量门槛时默认至少一只。
- history 默认 false，读取当前 Bond。aliveOnly 默认 true，关闭后也可计入仍保留关系的死亡动物。sameMap 默认 false，开启时要求主人与动物的 MapHeld 为同一非空地图。
- history 为 true 时读取个人经历，按首次记录的种族和类型筛选。minLost、maxLost 统计曾解除关系或死亡的不同伙伴，重建关系不会抹去经历。minDeaths、maxDeaths 统计在羁绊期间发生的死亡次数。历史模式不接受 aliveOnly 和 sameMap。

### 进度提示

showCheckerProgress 默认 false，仅在特性健康状态应用配置上开启。提示框按数值下限分行显示当前值、目标值和进度条。某一行达标不代表全部条件成立。只设上限、否定条件、无法量化的组合不会自动生成进度条。查看进度不调用 Check、发奖励或消耗冷却，显示的来源是角色当前记录和存档快照。已有特性需要显式开启才显示。

## 修改与回归

增加检测器时对照同类实现检查缓存键能否区分两套参数。验证同角色不同阈值、不同角色同阈值及冷却结束。

**关联导航**　[特性健康状态运行时](../../03%20Traits%20特性核心/Runtime%20运行时状态/README.md) · [事件计数器](../Counters%20计数系统/README.md) · [缓存与统一调度](../../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)
