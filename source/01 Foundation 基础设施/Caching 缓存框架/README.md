# 缓存与统一调度

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　切换存档仍出现上一局数据，或周期任务没有执行。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [CacheHostCatalog_缓存宿主清单.cs](../../00%20Bootstrap%20启动入口/Registration%20注册装配/CacheHostCatalog_缓存宿主清单.cs) | 新增核心缓存时在 CreateHosts 登记最外层宿主。清单顺序影响同优先级缓存的清理顺序。 |
| [CacheRegistry_缓存注册中心.cs](CacheRegistry_缓存注册中心.cs) | 从 EnsureInitialized 到 DiscoverAndRegisterCaches。先查核心缓存显式登记，再查反射发现和同名处理。按范围清除看 ClearByScope，单项清除看 ClearByName。 |
| [QingCacheManagerBase_缓存管理器基类.cs](QingCacheManagerBase_缓存管理器基类.cs) | 沿基类查缓存名称、作用域及清理接口。新增缓存前确定唯一名称和失效条件。 |
| [TraitColorCache_特性颜色缓存.cs](../../03%20Traits%20特性核心/TraitRarity%20特性稀有度/TraitColorCache_特性颜色缓存.cs) | 以特性颜色为例，找到桥接代码，再回到设置写入处核对清理范围。 |
| [GameComponent_UnifiedTickScheduler_统一Tick调度器.cs](../Scheduling%20调度系统/GameComponent_UnifiedTickScheduler_统一Tick调度器.cs) | 周期任务查 PerformRegistrations、BuildBuckets 与 GameComponentTick。查清注册方、执行间隔以及新游戏和读档两条入口。 |
| [GameComponent_HediffExtension_生命周期初始化.cs](../../03%20Traits%20特性核心/Runtime%20运行时状态/GameComponent_HediffExtension_生命周期初始化.cs) | 从 InitializePlayingState 所在文件定位 ClearAllCaches，核查重建时机。 |

## 状态归属

模组入口在读取设置前调用 `BindCacheHosts`，首次 `EnsureInitialized` 才创建清单。绑定前访问会警告并返回，后续访问可重试。绑定后先递归查找显式宿主中的桥接类，再扫描程序集补充遗漏。初始化异常仍按原有失败标记降级。

注册中心负责协调清理。具体缓存负责自己的数据，调度器管理执行时机。

## 缓存命中统计

[模组入口](../../08%20Settings%20模组设置/Entry%20设置与入口/QingMod_模组入口.cs)加载设置后调用 `BindCacheTotalsProvider`。`CacheRegistry.ReadCacheTotals` 只汇总已注册且开启统计的缓存，不触发初始化。[性能监控](../../10%20Diagnostics%20调试与诊断/Performance%20性能监控/PerfMonitor_性能采样.cs)负责采样基线和窗口增量。窗口暂停期间的访问不计入恢复后的增量。单项明细仍从 `RegisteredCaches` 读取。

## 修改与回归

新开一局、读旧档、再换档，检查数据是否重建及任务是否重复注册。实时读取约束见 AGENTS.md §2.5。

**关联导航**　[特性健康状态运行时](../../03%20Traits%20特性核心/Runtime%20运行时状态/README.md) · [设置入口、保存与生效](../../08%20Settings%20模组设置/README.md)
