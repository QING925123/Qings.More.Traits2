---
name: waylith-development
description: 为新特性、技能、护盾、动画、界面、资源和批量模拟选择已验证的 Waylith 能力。需要分析引擎开销、核实版本、执行专项回归或复查 ShaderLab 证据时使用。
---

# Waylith 开发流程

先读 [项目约束](../../../AGENTS.md) §2、§7、§9。版本、引用来源、执行授权与冻结范围以该文件为准。科研依据查 [引擎指南](../../../1.7Waylith%20新引擎特性指南.md)，按下表只读需要的章节。普通文案或数值调整沿用原检查。

1. **策划**　先说明玩家能观察到的变化和不可变化的玩法规则。查 [选型与成熟度](references/technology-selection.md)，列出同类实现、最小方案、放弃条件和验证方法。复杂需求直接套 [策划模板](templates/plan.md)。
2. **实现**　获批后从现有 Def、扩展、工作器或渲染器接入。先核实原版调用面与引用。复用实例见 [范例库](examples/README.md)。不为技术展示新增常驻循环。
3. **验证**　按 [测试表](references/validation.md) 选择专项，记录结果及未覆盖项。性能结论注明样本、分配和端到端开销，游戏表现需独立证据。
4. **交付**　用 [验证记录](templates/evidence.md) 汇总可复现的结果。新能力确认后在指南记录依据，再更新成熟度表。原型不随正式模组分发。

| 任务 | 必读 | 专项名称 |
|---|---|---|
| 技能、被动、连接、区域特效 | [特效](references/visual-effects.md) · [动作](references/animation.md) | effects 或 ability |
| 护盾、材质、片元程序 | [着色器](references/shader.md) | shader |
| 范围、筛选、缓存和性能问题 | [性能](references/performance.md) | radius |
| 图鉴、面板和输入 | [界面](references/interface.md) | interface |
| 贴图、声音、视频与打包 | [资源](references/resources.md) | 资源检查与对应游戏场景 |
