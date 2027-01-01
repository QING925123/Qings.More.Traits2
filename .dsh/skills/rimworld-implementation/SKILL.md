---
name: rimworld-implementation
description: 核对 RimWorld 原版程序集和 Def，编写 XML、PatchOperation、xpath 或 Harmony 补丁，排查加载、装配和兼容问题。
---

# 机制实现

接入引擎 API 前核实安装源、调用者与接口，按 [Waylith 选型](../waylith-development/references/technology-selection.md) 选择现成入口。地图自定义材质按 [Shader 检查](../waylith-development/references/shader.md) 保留回退。

先从同类功能追踪数据到执行入口。依次检查 Def 配置、已有扩展和工作器。确实需要改变原版调用时才进入 Harmony 流程。

| 当前问题 | 按需阅读 | 需要得到的结果 |
|---|---|---|
| 字段或签名是否存在，哪些路径会调用 | [原版 API 与工具选择](references/api.md) | 目标版本、上下文、签名及证据边界 |
| Def、继承、条件、xpath、重复注入 | [Def 与 XML 补丁](references/xml.md) | 预期命中对象、缺失分支与重复应用结果 |
| 拦截、替换、装配、补丁冲突 | [Harmony 补丁](references/harmony.md) 和 [原版 API](references/api.md) | 调用者、重写、已有补丁、归属和兼容风险 |

改变原版行为前把影响面写进方案。涉及 C# 生命周期和性能时查 [工程维护](../rimworld-engineering/SKILL.md)。按 [交付清单](../build-and-review/references/review.md) 分别报告静态核查、编译和运行证据。
