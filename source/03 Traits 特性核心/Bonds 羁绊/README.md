# 羁绊与来源追踪

[返回架构地图](../../ARCHITECTURE.md)

## 新增与调整

在 [QING_Bonds.xml](../../../MoreTraits/1.7/Defs/HediffDefs/QING_Bonds.xml) 复制一个定义。使用不同成员列表或单一成员名，按人数升序填入完整档位。保持已发布的 defName 和档位顺序，旧档按索引保存提示记录。成员特性无需重复登记。

[QING_BondDef](BondDef_羁绊定义.cs) 继承 HediffDef。PostLoad 使原版 stages 和 comps.0.stages 指向相同档位，英文沿用这两组路径。历史 messageKey、descriptionKey 在新定义里存放直接注入的文本。ResolveReferences 自动补入 TraitHediffExtension，交由现有运行时管理授予、抑制与多来源移除。缺少可选 DLC 时跳过缺失成员。

## 运行与回归

- [地图扫描](GlobalBondScanCache_羁绊全局扫描缓存.cs) 共享成员匹配结果。[健康组件](HediffComp_TraitBond_羁绊.cs) 按原周期读取，ApplyLevel 同时更新属性与特殊效果。首次授予立即生效，提示仍待首次检查。
- [效果](BondEffect_羁绊效果.cs) 在 XML 中按 Class 组合。全局正数效果重写 GlobalValue，由 [状态表](BondStageState_羁绊阶级状态.cs) 按类型取最大值。个人效果用 Source 查询持有者。新增机制在对应游戏事件处消费，禁止逐次扫描殖民者。
- 读档保留 currentActivatedCount、lastCheckTick、currentStageIndex 和 stageMessageShown。全局效果随游戏缓存清空，首次检查重建。
- 测试人数刚好跨档、降档再升档、同一角色持有多个成员特性、另一地图仍有满档成员、最后一名来源移除、旧档重载与跨档切换。核实提示次数、个人免疫、全局倍率与制造建造概率。

**关联导航**　[特性健康状态运行时](../Runtime%20运行时状态/README.md) · [特性池、标签与稀有度](../TraitPool%20特性池/README.md)
