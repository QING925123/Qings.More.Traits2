# 特性健康状态运行时

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　条件满足却没获得状态，移除特性后仍残留，或读档后效果重复。

## 来源与读档

特性运行实例保存持有的状态引用，状态本身另存主要来源。读档先恢复引用和全部角色的索引，再核对来源并释放失效项。暂停时移除、尚未处理事件就存档也走这条路径。工作器提前创建状态时调用 `MarkCreatedEffect`，只标记新实例。共享状态由最后一个来源释放。

特性技能按实际创建的实例保存 `qingTraitGranted`。旧档缺少该字段时，只推断由本包特性配置的本包普通技能。测试时另外保留一份角色原先就会同名技能的对照存档。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [B.xml](../../../MoreTraits/1.7/Defs/TraitDefs/Biotech/B.xml) | 搜索 TraitHediffExtension，记录特性 defName、hediffApplications 和目标 Hediff。 |
| [ModExtension_TraitHediff_特性健康状态扩展.cs](../DefExtensions%20Def扩展/ModExtension_TraitHediff_特性健康状态扩展.cs) | 对照 XML 字段及默认值。文件名与 XML 类名有差异，按声明的类型名反查。 |
| [GameComponent_HediffExtension_主框架.cs](GameComponent_HediffExtension_主框架.cs) | ExposeData 读写 RuntimeInstances。查 RebuildEventBuckets、ProcessEventBucket 和 DoTickInternal，区分事件触发和轮询。 |
| [GameComponent_HediffExtension_实例管理与清理.cs](GameComponent_HediffExtension_实例管理与清理.cs) | 生成后查 RefreshSpawnedPawn。移除时查 RemoveTraitEffects，有匹配实例时注销，没有时走 CleanupHediffsBySourceTrait。范围效果由实例按来源释放。 |
| [TraitHediffRuntimeInstance_主框架.cs](TraitHediffRuntimeInstance_主框架.cs) | 从 Tick、TickPolled 到 TickCore，确认是否需要轮询及上下文是否更新。 |
| [TraitHediffRuntimeInstance_条件检查.cs](TraitHediffRuntimeInstance_条件检查.cs) | 沿 checker.Check(context) 查过滤与条件组合。 |
| [TraitHediffRuntimeInstance_Hediff应用.cs](TraitHediffRuntimeInstance_Hediff应用.cs) | 沿 ApplyToPawn、ApplyValidated、AttachSource 查目标与来源。范围效果查 ApplyRadiusEffect。 |
| [TraitHediffRuntimeInstance_Hediff移除与事件.cs](TraitHediffRuntimeInstance_Hediff移除与事件.cs) | 检查移除时如何识别属于当前来源的状态，并核对事件清理。 |
| [TraitSilence_特性静默.cs](../Silence%20特性静默/TraitSilence_特性静默.cs) | 静默区域内单独检查 Suppresses、BlocksAbility 与 RefreshPawn。 |

## 状态归属

框架按应用条件和目标资格挂载状态。已有实例通过来源标记认领，重复刷新保留原实例，多个来源共享时只释放失效的来源，最后一个来源消失才由框架移除状态。没有归属证据的同名状态不接管。

组件自行维护计数、计时、严重度、存档和主动移除。一次性任务使用 applyOnce 防止完成后重新挂载。读档先恢复 qingOwnedInstances，再由有效特性补齐来源。离图或静默时冻结进度。旧标记接口和配置 Def 仅为扩展保留一个版本。

## 修改与回归

用两个来源授予相同状态，移除其中一个，再测试离开范围和读档。剩余有效来源应继续生效。

**关联导航**　[条件检测](../../04%20Systems%20通用玩法系统/Conditions%20条件检测/README.md) · [语义事件与特性增减](../../01%20Foundation%20基础设施/Events%20事件总线/README.md) · [羁绊与来源追踪](../Bonds%20羁绊/README.md) · [缓存与统一调度](../../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)
