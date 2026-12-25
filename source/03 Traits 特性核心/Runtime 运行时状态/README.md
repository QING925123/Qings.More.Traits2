# 特性健康状态运行时

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　条件满足却没获得状态，移除特性后仍残留，或读档后效果重复。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [B.xml](../../../MoreTraits/1.7/Defs/TraitDefs/Biotech/B.xml) | 搜索 TraitHediffExtension，记录特性 defName、hediffApplications 和目标 Hediff。 |
| [ModExtension_TraitHediff_特性健康状态扩展.cs](../DefExtensions%20Def扩展/ModExtension_TraitHediff_特性健康状态扩展.cs) | 对照 XML 字段及默认值。文件名与 XML 类名有差异，按声明的类型名反查。 |
| [GameComponent_HediffExtension_主框架.cs](GameComponent_HediffExtension_主框架.cs) | ExposeData 读写 RuntimeInstances。查 RebuildEventBuckets、ProcessEventBucket 和 DoTickInternal，区分事件触发和轮询。 |
| [GameComponent_HediffExtension_实例管理与清理.cs](GameComponent_HediffExtension_实例管理与清理.cs) | 生成后查 RefreshSpawnedPawn。移除时查 RemoveTraitEffects，有匹配实例时注销，没有时走 CleanupHediffsBySourceTrait。范围效果由实例按来源释放。 |
| [TraitHediffRuntimeInstance_主框架.cs](TraitHediffRuntimeInstance_主框架.cs) | 从 Tick、TickPolled 到 TickCore，确认是否需要轮询及上下文是否更新。 |
| [TraitHediffRuntimeInstance_条件检查.cs](TraitHediffRuntimeInstance_条件检查.cs) | 沿 checker.Check(context) 查过滤与条件组合。自管理组件还要查 IsSelfManagedHediff。 |
| [TraitHediffRuntimeInstance_Hediff应用.cs](TraitHediffRuntimeInstance_Hediff应用.cs) | 沿 ApplyToPawn、ApplyValidated、AttachSource 查目标与来源。范围效果查 ApplyRadiusEffect。 |
| [TraitHediffRuntimeInstance_Hediff移除与事件.cs](TraitHediffRuntimeInstance_Hediff移除与事件.cs) | 检查移除时如何识别属于当前来源的状态，并核对事件清理。 |

## 状态归属

游戏组件持有实例集合，单个实例保存自身状态。读档重建索引时须保留来源关系。

## 修改与回归

用两个来源授予相同状态，移除其中一个，再测试离开范围和读档。剩余有效来源应继续生效。

**关联导航**　[条件检测](../../04%20Systems%20通用玩法系统/Conditions%20条件检测/README.md) · [语义事件与特性增减](../../01%20Foundation%20基础设施/Events%20事件总线/README.md) · [羁绊与来源追踪](../Bonds%20羁绊/README.md) · [缓存与统一调度](../../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)
