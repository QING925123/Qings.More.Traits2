---
name: trait-audit
description: 审计青的更多特性中的特性、羁绊和共享框架是否符合描述，追踪来源、抑制、存读档和交互问题。适用于机制体检和修复回归。
---

# 特性机制审计

遵守项目 AGENTS.md，先读项目 rimworld-mod-101。审计和修复分开授权。仅查询时只读既有索引、档案和源码。

1. 读 特性机制审计/README.md 与审计标准，按 Data/TraitIndex.json 中的 defName 核对当前定义。按 [机制分类](references/机制分类规则.md) 选样例。
2. 按 [清单](references/审计检查清单.md) 逐项记录证据。追踪 XML 到实际入口、状态变化和清理。涉及原版时按项目规定核实目标程序集。工具不可用则注明未知部分。
3. 有记录授权时按 Templates 和同类案例维护 Data/AuditStatus.json、Data/Findings.json。更新基线前先检查变动文件，保留旧结论和复核依据。执行 README 中的扫描、导出和测试，核对进度和链接。
4. 输出确认的问题、待核问题、设计选择、游戏复测步骤。不得将静态命中当作游戏实测。
