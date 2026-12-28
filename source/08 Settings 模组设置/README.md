# 设置入口、保存与生效

[返回架构地图](../ARCHITECTURE.md)

**排查场景**　设置页找不到、保存后丢失，或设置显示和实际机制不一致。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [QingMod_模组入口.cs](Entry%20设置与入口/QingMod_模组入口.cs) | 启动绑定和加载查构造函数，写入与刷新查 `WriteSettings`。窗口共享字段与懒加载纹理按初始化顺序集中声明。 |
| [ModSettings_模组设置.cs](Data%20设置数据/ModSettings_模组设置.cs) | 查 `Qing_ModSettings` 字段、默认值、原始定义值容器和排序枚举。 |
| [ModSettings_Persistence_设置持久化.cs](Data%20设置数据/ModSettings_Persistence_设置持久化.cs) | 查 `ExposeData` 的存档键、缺省值、读档补全及嵌套的颜色与稀有度记录。 |
| [ModSettings_Application_设置应用.cs](Data%20设置数据/ModSettings_Application_设置应用.cs) | 查 `EnsureInitialized`、`ApplySettings`、价格及颜色应用，以及事件开关和任务权重恢复。 |
| [ModSettings_Probabilities_特性概率.cs](Data%20设置数据/ModSettings_Probabilities_特性概率.cs) | 查各年龄段的数量分布、归一化和 `PickTraitCount` 抽取。 |
| [ModSettings_Navigation_页面导航.cs](Pages%20设置页面/ModSettings_Navigation_页面导航.cs) | 从 `DoSettingsWindowContents` 到 `DispatchTabContent`。键盘和点击共用 `SwitchTab`，二级标签由 `DoEventsSettings` 分派。 |
| [ModSettings_Events_事件设置.cs](Pages%20设置页面/ModSettings_Events_事件设置.cs) | 查原版与模组事件列表、行高和自定义事件的标签选择。 |
| [ModSettings_Quests_任务设置.cs](Pages%20设置页面/ModSettings_Quests_任务设置.cs) | 查任务列表的开关及行高。两种列表的名称偏移共用导航文件中的 `TaskLabelOffset`。 |
| [ModSettings_Traits_Main_特性设置主方法.cs](Traits%20特性设置/ModSettings_Traits_Main_特性设置主方法.cs) | 查特性设置页入口。行绘制与操作在不同分部文件，先定位控件再跟写入。 |
| [ModSettings_Traits_Operations_特性设置操作.cs](Traits%20特性设置/ModSettings_Traits_Operations_特性设置操作.cs) | 检查操作后 TraitPoolRegistry.InvalidateCache 的调用。颜色问题再查 ApplyColorSettings。 |
| [ModSettings_TraitTags_标签管理页.cs](Traits%20特性设置/ModSettings_TraitTags_标签管理页.cs) | 自定义标签的页面与编辑器从这里进入。 |
| [ModSettings_TraitMarkers_特性标记设置.cs](Traits%20特性设置/ModSettings_TraitMarkers_特性标记设置.cs) | 标记规则的设置入口。编辑器查 Dialog_TraitMarker，世界绘制查标记系统。 |
| [PawnMarkVisualDrawer_标记头顶绘制.cs](../04%20Systems%20通用玩法系统/Markers%20标记系统/PawnMarkVisualDrawer_标记头顶绘制.cs) | 设置值已保存却看不到标记时，核对头顶绘制条件。 |

## 状态归属

调试日志开关由 `Qing_ModSettings.ShowDebugLog` 保存。`Qing_Mod` 加载设置后通过 `BindDebugEnabledProvider` 给[日志工具](../10%20Diagnostics%20调试与诊断/Logging%20日志/LogUtil_日志工具.cs)绑定读取函数。两个 `Message` 重载在绑定前默认关闭，之后即时读取开关。常规报告、警告和错误不受此开关影响。

配置键包括 TraitMarkerRules、CustomTraitColors 和 TraitTagAssignments。设置保存、运行时应用和缓存刷新需分别核查。

读取设置前先绑定[核心缓存宿主清单](../00%20Bootstrap%20启动入口/Registration%20注册装配/CacheHostCatalog_缓存宿主清单.cs)的创建函数。同时通过 BindMethodWarmup 绑定[事件方法预热](../00%20Bootstrap%20启动入口/Registration%20注册装配/EventMethodWarmup_事件方法预热.cs)，此时不执行预热。读取后再绑定[缓存统计读取函数](../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)。统计基线由性能监控管理，设置层只负责绑定。

## 修改与回归

新增字段时核对旧配置缺键时的默认值。验证即时生效、关闭重开、重新启动和恢复默认值。

**关联导航**　[特性池、标签与稀有度](../03%20Traits%20特性核心/TraitPool%20特性池/README.md) · [缓存与统一调度](../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)
