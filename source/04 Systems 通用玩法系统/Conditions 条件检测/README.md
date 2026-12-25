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

## 修改与回归

增加检测器时对照同类实现检查缓存键能否区分两套参数。验证同角色不同阈值、不同角色同阈值及冷却结束。

**关联导航**　[特性健康状态运行时](../../03%20Traits%20特性核心/Runtime%20运行时状态/README.md) · [事件计数器](../Counters%20计数系统/README.md) · [缓存与统一调度](../../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)
