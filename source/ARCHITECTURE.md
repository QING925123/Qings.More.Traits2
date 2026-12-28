# 青的更多特性 · 源码架构地图

从玩家看到的现象选入口。各系统页面按排查顺序链接到源码与配置，末尾列出状态归属和建议回归场景。回归场景供修改后验证，不代表已经实测。

为什么保留单 DLL、哪些层互相依赖、如何重新试拆，见[程序集拆分评估](ASSEMBLIES.md)。

## 按问题定位

| 想查什么 | 系统导航 |
|---|---|
| 原版方法没进补丁，或同一目标重复执行 | [补丁发现与装配](01%20Foundation%20基础设施/Harmony%20补丁框架/README.md) |
| 切换存档仍出现上一局数据，或周期任务没有执行 | [缓存与统一调度](01%20Foundation%20基础设施/Caching%20缓存框架/README.md) |
| 特性已经出现在面板上，技能、状态或回调却没有生效 | [语义事件与特性增减](01%20Foundation%20基础设施/Events%20事件总线/README.md) |
| 工作器已编译，但特性增减、伤害或周期回调没有进入 | [特性工作器](03%20Traits%20特性核心/TraitWorkers%20工作器/README.md) |
| 条件满足却没获得状态，移除特性后仍残留，或读档后效果重复 | [特性健康状态运行时](03%20Traits%20特性核心/Runtime%20运行时状态/README.md) |
| 凑齐组合却没升阶，或重复弹出阶段消息 | [羁绊与来源追踪](03%20Traits%20特性核心/Bonds%20羁绊/README.md) |
| 某个特性抽不到、标签筛选不对，或设置修改后颜色没更新 | [特性池、标签与稀有度](03%20Traits%20特性核心/TraitPool%20特性池/README.md) |
| 条件一直不成立，或环境变化后仍返回上次结果 | [条件检测](04%20Systems%20通用玩法系统/Conditions%20条件检测/README.md) |
| 事件未触发、同一事件重复发奖，或选择信没有候选 | [玩法事件、冷却与选择信](04%20Systems%20通用玩法系统/EventTriggers%20事件触发/README.md) |
| 伤害、击杀或睡眠计数停滞，达标却没发奖励 | [事件计数器](04%20Systems%20通用玩法系统/Counters%20计数系统/README.md) |
| 触发成功却没发奖励、对象错误或只出现消息 | [奖励执行与目标选择](04%20Systems%20通用玩法系统/Rewards%20奖励系统/README.md) |
| 伤害穿透异常、资源扣错、击破后不恢复或只有画面异常 | [护盾吸收、资源与显示](04%20Systems%20通用玩法系统/Shield%20护盾系统/README.md) |
| 吞噬任务中断、星录丢失、强化不生效或界面不同步 | [万象归墟](05%20Features%20具体玩法/StarAbyss%20万象归墟/README.md) |
| 设置页找不到、保存后丢失，或设置显示和实际机制不一致 | [设置入口、保存与生效](08%20Settings%20模组设置/README.md) |

## 按职责定位分文件实现

每行属于同一个 C# 类型。先查主文件里的状态和入口，再按问题跳到对应的分文件。新增分文件时，在工程清单中紧跟同一类型登记。

| 主文件 | 按问题跳转 |
|---|---|
| [Markdown 渲染与作用域](07%20Interface%20通用界面/Rendering%20界面绘制/MarkdownRenderer_Markdown渲染器.cs) | [文本解析](07%20Interface%20通用界面/Rendering%20界面绘制/MarkdownRenderer_Parsing_文本解析.cs) · [块级绘制](07%20Interface%20通用界面/Rendering%20界面绘制/MarkdownRenderer_Blocks_块级绘制.cs) · [图片与交互](07%20Interface%20通用界面/Rendering%20界面绘制/MarkdownRenderer_Media_图片与交互.cs) · [富文本绘制](07%20Interface%20通用界面/Rendering%20界面绘制/MarkdownRenderer_RichText_富文本绘制.cs) · [缩进与高度](07%20Interface%20通用界面/Rendering%20界面绘制/MarkdownRenderer_Layout_缩进与高度.cs) |
| [特性监视窗口](05%20Features%20具体玩法/TraitMonitor%20特性监视/Window_TraitMonitorConsole_特性监视窗口.cs) | [性能监控](05%20Features%20具体玩法/TraitMonitor%20特性监视/Window_TraitMonitorConsole_Performance_性能监控.cs) · [筛选栏](05%20Features%20具体玩法/TraitMonitor%20特性监视/Window_TraitMonitorConsole_Filters_筛选栏.cs) · [数据采集与排序](05%20Features%20具体玩法/TraitMonitor%20特性监视/Window_TraitMonitorConsole_Rows_数据采集与排序.cs) · [角色列表绘制](05%20Features%20具体玩法/TraitMonitor%20特性监视/Window_TraitMonitorConsole_Drawing_角色列表绘制.cs) |
| [词条手册窗口](05%20Features%20具体玩法/Glossary%20特性手册/Window_GlossaryBook_词条手册窗口.cs) | [特性浏览器](05%20Features%20具体玩法/Glossary%20特性手册/Window_GlossaryBook_Browser_特性浏览器.cs) · [页面导航与内容缓存](05%20Features%20具体玩法/Glossary%20特性手册/Window_GlossaryBook_PageNavigation_页面导航与内容缓存.cs) · [来源筛选与排序](05%20Features%20具体玩法/Glossary%20特性手册/Window_GlossaryBook_Filtering_来源筛选与排序.cs) · [特性提示](05%20Features%20具体玩法/Glossary%20特性手册/Window_GlossaryBook_Tooltips_特性提示.cs) |
| [动态触发器生命周期](04%20Systems%20通用玩法系统/StatusEffects%20状态效果/Triggers%20触发器/HediffComp_DynamicTrigger_动态触发器.cs) | [条件调度](04%20Systems%20通用玩法系统/StatusEffects%20状态效果/Triggers%20触发器/HediffComp_DynamicTrigger_Evaluation_条件调度.cs) · [检测器配置](04%20Systems%20通用玩法系统/StatusEffects%20状态效果/Triggers%20触发器/HediffComp_DynamicTrigger_Checkers_检测器配置.cs) · [单项条件判定](04%20Systems%20通用玩法系统/StatusEffects%20状态效果/Triggers%20触发器/HediffComp_DynamicTrigger_Single_单项条件判定.cs) · [环境与周边判定](04%20Systems%20通用玩法系统/StatusEffects%20状态效果/Triggers%20触发器/HediffComp_DynamicTrigger_Environment_环境与周边判定.cs) · [组合判定与上下文](04%20Systems%20通用玩法系统/StatusEffects%20状态效果/Triggers%20触发器/HediffComp_DynamicTrigger_Context_组合判定与上下文.cs) |
| [攻击效果执行入口](03%20Traits%20特性核心/Effects%20特性效果/Comp_TraitAttackEffect_特性攻击效果组件.cs) | [阈值触发](03%20Traits%20特性核心/Effects%20特性效果/Comp_TraitAttackEffect_Threshold_阈值触发.cs) · [攻击过滤与免疫](03%20Traits%20特性核心/Effects%20特性效果/Comp_TraitAttackEffect_Filters_攻击过滤与免疫.cs) · [状态与缴械](03%20Traits%20特性核心/Effects%20特性效果/Comp_TraitAttackEffect_Effects_状态与缴械.cs) · [吸血结算](03%20Traits%20特性核心/Effects%20特性效果/Comp_TraitAttackEffect_LifeSteal_吸血结算.cs) · [击退与点燃](03%20Traits%20特性核心/Effects%20特性效果/Comp_TraitAttackEffect_Knockback_击退与点燃.cs) |

角色面板、特性设置、监视窗口和词条手册共用[稀有度排序权重](03%20Traits%20特性核心/TraitRarity%20特性稀有度/RarityOrder_稀有度排序.cs)。调整未定档的显示位置时，只改对应调用方。标签和候选条目的读写边界见[特性池导航](03%20Traits%20特性核心/TraitPool%20特性池/README.md)。

## 三条容易混淆的执行路径

箭头表示常见调用或数据流向。不同分支受配置和运行条件控制。图中省略了部分直接调用和兼容补丁。

```mermaid
flowchart TD
    A[特性获得或移除] --> B[特性管理补丁 NotifyChange]
    B --> C[语义事件总线]
    C --> D[工作器派发]
    C --> E[技能与健康状态同步]
    E --> F[健康状态运行时]
    F --> G[条件检测]
    H[结婚等玩法节点] --> I[事件触发中心]
    I --> J[选择信与候选生成]
    I --> K[奖励执行器]
    L[受伤等计数通知] --> M[角色身上的事件计数器]
    M -->|达到条件| K
```

- **启动或读档慢**　[方法预热清单](00%20Bootstrap%20启动入口/Registration%20注册装配/EventMethodWarmup_事件方法预热.cs)负责准备方法。配置路由随每次初始化重建，方法预热与实际事件处理分别排查。
- **特性已获得但效果缺失**　从特性增减补丁查到语义事件，再按消失的是技能、状态还是工作器回调选择分支。仅编辑器复现时查角色编辑器兼容补丁。
- **事件奖励没有出现**　以 `QING.Event.Marriage` 为例，先查触发节点与事件键是否相同，再查冷却、一次性记录、选择信分支，最后核对奖励目标。
- **计数未达标**　先看生产者是否给正确角色发送 `NotifyCounter`，再看组件的剩余值。只有进入结算后才需要检查奖励执行器。

## 新文件放在哪里

优先跟随现有功能。同一个玩法的补丁、组件、窗口和缓存可以放在一起。只有多处共用且语义相同的实现才考虑提到公共目录。目录编号只控制排序，整个工程仍编译到一个程序集，现有跨目录引用允许双向存在。

| 目录 | 先在这里找 | 容易找错的地方 |
|---|---|---|
| [00 Bootstrap 启动入口](00%20Bootstrap%20启动入口) | 补丁模块、游戏生命周期接入、[缓存宿主清单](00%20Bootstrap%20启动入口/Registration%20注册装配/CacheHostCatalog_缓存宿主清单.cs) | 启动与保存见 [08 的入口文件](08%20Settings%20模组设置/Entry%20设置与入口/QingMod_模组入口.cs) |
| [01 Foundation 基础设施](01%20Foundation%20基础设施) | 补丁注册与装配、缓存框架、事件总线 | 具体补丁跟随功能，注册模块见 00 |
| [02 Shared 公共能力](02%20Shared%20公共能力) | 文本、数值、随机数、角色和地图工具 | 完整的可复用玩法机制见 04 |
| [03 Traits 特性核心](03%20Traits%20特性核心) | 特性增减、[事件处理器](03%20Traits%20特性核心/EventHandlers%20事件处理器/TraitEventHandlers_特性事件处理器.cs)、工作器、运行时、羁绊、特性池与稀有度 | 单个特性的专属实现见 05 |
| [04 Systems 通用玩法系统](04%20Systems%20通用玩法系统) | 条件、奖励、事件触发、计数、护盾、伤害和标记 | 语义事件派发见 01 |
| [05 Features 具体玩法](05%20Features%20具体玩法) | 特性专属机制、工业、交易、手册、公告与万象归墟 | 先查 TraitFeatures 下的中文名及文件名 |
| [06 Content 游戏内容](06%20Content%20游戏内容) | 常规技能、物品、建筑、任务和配方 | 已有独立玩法的内容先查 05 |
| [07 Interface 通用界面](07%20Interface%20通用界面) | 主题、通用控件、窗口基类和公共弹窗 | 玩法窗口优先查对应功能 |
| [08 Settings 模组设置](08%20Settings%20模组设置) | 模组入口、[配置数据](08%20Settings%20模组设置/Data%20设置数据)、[页面导航](08%20Settings%20模组设置/Pages%20设置页面/ModSettings_Navigation_页面导航.cs)与设置页面 | 世界中的标记绘制见 04 |
| [09 Compatibility 模组兼容](09%20Compatibility%20模组兼容) | 第三方适配、兼容门面与防护补丁 | 有些功能的联机处理就近放在功能内部 |
| [10 Diagnostics 调试与诊断](10%20Diagnostics%20调试与诊断) | 日志、启动计时与性能采样 | 具体缓存清理和调度见 01 |

### 按功能查专用工具

- [特性通知](03%20Traits%20特性核心/Notifications%20特性通知/MessageSystem_消息系统.cs)处理获得特性时的消息与重复提示。
- [受伤记忆](04%20Systems%20通用玩法系统/Damage%20伤害系统/InjuryMemoryUtility_受伤记忆工具.cs)由最近受伤检测器调用，关联 `QING_Thought_RecentlyInjured`。
- [堆叠限制修复](09%20Compatibility%20模组兼容/ExternalMods%20第三方模组/StackLimitFixer_堆叠限制修复.cs)处理 OgreStack 兼容、延迟检查及关键物品的堆叠保护。

## 从配置追到实现

1. 从 [加载目录声明](../MoreTraits/LoadFolders.xml) 确认生效路径。在 [定义目录](../MoreTraits/1.7/Defs) 搜索 `defName`，同时检查父模板与 [XML 补丁](../MoreTraits/1.7/Patches)。
2. 顺着 XML 的 `Class`、类字段、扩展名或工作器绑定查源码。文件名与类型名可能不同，分部类还要查同名声明。
3. 在 [工程编译清单](QING_Traits.csproj) 确认文件已登记，再查注册或派发入口。编译通过无法单独证明游戏中已触发。
4. 找到实际写入者。读档异常查 `ExposeData`、`CompExposeData` 和存档键，显示异常核对读取方与缓存失效点。先查同一状态是否有多个来源，再修改清理逻辑。

在仓库根目录使用 PowerShell 搜索，例如追踪盗窃癖的定义与工作器绑定。

```powershell
rg -n -F 'QING_DQP' MoreTraits/1.7/Defs source -g '*.xml' -g '*.cs'
rg -n -F 'TraitWorkerDispatch.OnTraitAdded' source -g '*.cs'
```

[工程约定和构建命令](../AGENTS.md) 见 §6、§8。旧路径可在 [迁移清单](SourceMigration_源码迁移清单.csv) 中反查。清单记录迁移时的快照，当前路径以工程为准。移动入口时同步更新本页和引用它的系统导航。

## 迁移后的路径调整

迁移快照保留最初的落点。以下四个文件后来又调整了归属，链接指向当前源码。

| 快照中的位置 | 当前位置 |
|---|---|
| `02 Shared 公共能力/Map 地图与建筑/StackLimitFixer_堆叠限制修复.cs` | [09 Compatibility 模组兼容/ExternalMods 第三方模组/StackLimitFixer_堆叠限制修复.cs](09%20Compatibility%20模组兼容/ExternalMods%20第三方模组/StackLimitFixer_堆叠限制修复.cs) |
| `02 Shared 公共能力/Notifications 通知/MessageSystem_消息系统.cs` | [03 Traits 特性核心/Notifications 特性通知/MessageSystem_消息系统.cs](03%20Traits%20特性核心/Notifications%20特性通知/MessageSystem_消息系统.cs) |
| `02 Shared 公共能力/Pawn 角色工具/InjuryMemoryUtility_受伤记忆工具.cs` | [04 Systems 通用玩法系统/Damage 伤害系统/InjuryMemoryUtility_受伤记忆工具.cs](04%20Systems%20通用玩法系统/Damage%20伤害系统/InjuryMemoryUtility_受伤记忆工具.cs) |
| `08 Settings 模组设置/Entry 设置与入口/ModSettings_模组设置.cs` | [08 Settings 模组设置/Data 设置数据/ModSettings_模组设置.cs](08%20Settings%20模组设置/Data%20设置数据/ModSettings_模组设置.cs) |
