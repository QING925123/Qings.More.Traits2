# 性能与缓存

1. 先估算调用次数 × 角色或目标数量 × 单次遍历规模。检查 Tick、StatPart、ThoughtWorker 和界面重绘中是否存在全图扫描、重复解析 Def、闭包或临时集合。优先减少无效调用。
2. 事件足够时复用事件。确需轮询时先查 `GameComponent_TraitWorkerTicker` 与 `GameComponent_UnifiedTickScheduler.Register` 的已有驱动、间隔和错峰规则。避免同一任务双重调度，确认允许的延迟。
3. 新增缓存前查 `QING_TraitCache`、`MapTraitCache` 及其清理机制。写清键是否包含地图、角色、等级和来源，何时失效，谁释放引用。特性抑制与恢复、变换装备、转图和切档后都要考虑。需要即时值的计算不要迁就缓存。
4. 比较相同存档、模组组合、速度和操作下的耗时、分配和行为。记录采样方法，区分峰值与常态。按需读 [性能分析](../../../references/dotnet/analyzing-dotnet-performance/SKILL.md) 或 [微基准](../../../references/dotnet/microbenchmarking/SKILL.md)。没有实测时只报告复杂度变化和待验证假设。

上游微基准文档 `writing-benchmarks.md` 中的调优链接多写了一层目录。查阅内存随机化与迭代初始化时直接打开 [BenchmarkDotNet 运行机制与调优](../../../references/dotnet/microbenchmarking/references/bdn-internals-and-tuning.md)。
