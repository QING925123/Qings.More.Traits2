---
name: trait-development
description: 新增或修改 TraitDef、特性机制、稀有度、标签、心情和组合平衡。核对现有获取路径、登记、双栏悬停、自动生成和机制补充。
---

# 特性开发

按[新增与修改流程](references/trait-def.md)从玩法配置开始。先列出原提示与机制面板各自已有的内容，再决定需要补哪些中文、翻译哪些字段。无需补充就省略面板扩展。

策划新特性时判断是否需要动作、持续表现或批量筛选。复杂机制套用 [选型表](../waylith-development/references/technology-selection.md) 与 [策划模板](../waylith-development/templates/plan.md)，先写清关闭表现后必须保持的结果。

从 defName 和具体等级定位定义、父模板、获取入口、消费代码与翻译。先确认希望改变的玩家体验和需要保留的行为。

- **新增特性**同时读 [特性实现与同步](references/trait-def.md) 和 [平衡与登记](references/balance.md)。先决定作用条件、限制与代价，再选择数据配置或现有扩展。
- **改现有特性**按改动选读。改结构查实现，改强度、筛选或情绪查平衡。普通数值调整核对加算、乘算、叠加与相邻机制，不顺手重定档。
- **所有特性变更**都按 [特性文案](../trait-writing/SKILL.md) 逐项核对实际机制和中英说明，包括只改关联行为、数值或文案的情况。需要批量铺键或回填时查 [翻译流程](../translation-pipeline/SKILL.md)。
- 涉及状态或组合时用 [特性审计](../trait-audit/SKILL.md) 选择回归场景。交付前按 [构建与交付](../build-and-review/SKILL.md) 区分新增缺失和已知特殊项。
