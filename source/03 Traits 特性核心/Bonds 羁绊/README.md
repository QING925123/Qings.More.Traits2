# 羁绊与来源追踪

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　凑齐组合却没升阶，或重复弹出阶段消息。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [QING_Bonds.xml](../../../MoreTraits/1.7/Defs/HediffDefs/QING_Bonds.xml) | 先找目标羁绊和所需特性，再对照组件属性与阶段配置。 |
| [HediffCompProperties_TraitBond_羁绊.cs](HediffCompProperties_TraitBond_羁绊.cs) | 核对列表、阈值和默认配置。 |
| [HediffComp_TraitBond_羁绊.cs](HediffComp_TraitBond_羁绊.cs) | 从 CompPostTick 看检查时机，再查 UpdateActivatedTraits、UpdateHediffSeverity、CheckStageChanges 和 ShowStageMessage。 |
| [GlobalBondScanCache_羁绊全局扫描缓存.cs](GlobalBondScanCache_羁绊全局扫描缓存.cs) | 涉及全局扫描时核对缓存范围和刷新点。 |
| [HediffComp_TraitSource_来源标记.cs](HediffComp_TraitSource_来源标记.cs) | 多个来源授予同一健康状态时，从来源标记回查运行时的 AttachSource。 |
| [SelfManagedHediffConfigDef_自管理健康状态配置.cs](SelfManagedHediffConfigDef_自管理健康状态配置.cs) | 自管理组件按类名解析。移动类型或更改命名空间前核对配置和解析失败日志。 |

## 状态归属

羁绊组件通过 CompExposeData 保存 currentActivatedCount、currentStageIndex 和 stageMessageShown 等字段。

## 修改与回归

修改阈值时测试刚好达标、跌回前一阶、再次达标和阶段中读档，区分状态变化与提示变化。

**关联导航**　[特性健康状态运行时](../Runtime%20运行时状态/README.md) · [特性池、标签与稀有度](../TraitPool%20特性池/README.md)
