# 语义事件与特性增减

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　特性已经出现在面板上，技能、状态或回调却没有生效。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [PatchManager_Trait_特性管理.cs](../../00%20Bootstrap%20启动入口/PatchModules%20补丁模块装配/PatchManager_Trait_特性管理.cs) | 从 GainTrait_Post 或 RemoveTrait_Post 进 NotifyChange，确认角色、特性实例和增减方向。生成中的角色还要检查 Generated。 |
| [EventManager_语义事件总线.cs](EventManager_语义事件总线.cs) | 搜 TriggerEvent、TriggerEventImmediately 和 FinalizeInit。排队前失效索引，再去重并入队。立即派发直接调用处理器。 |
| [TraitEventHandlers_特性事件处理器.cs](../../03%20Traits%20特性核心/EventHandlers%20事件处理器/TraitEventHandlers_特性事件处理器.cs) | 搜 TraitEventRoutes、InvalidateIndexes 和 SyncTraitAdded。路由按定义选择技能、健康状态与消息处理，工作器另查 HasWorker。移除分支搜 OnTraitRemoved。 |
| [TraitAbilityUtility_特性能力工具.cs](../../03%20Traits%20特性核心/Effects%20特性效果/TraitAbilityUtility_特性能力工具.cs) | 技能缺失或残留时，查 OnTraitAdded 和 OnTraitRemoved，再沿引用计数定位其他来源。 |
| [TraitHediffUtility_特性健康状态工具.cs](../../03%20Traits%20特性核心/Runtime%20运行时状态/TraitHediffUtility_特性健康状态工具.cs) | 状态缺失时看 SyncTraitAdded，移除时沿 OnTraitRemoved 进入[实例管理与清理](../../03%20Traits%20特性核心/Runtime%20运行时状态/GameComponent_HediffExtension_实例管理与清理.cs)的 RemoveTraitEffects。 |
| [Patch_角色编辑器.cs](../../09%20Compatibility%20模组兼容/ExternalMods%20第三方模组/Patch_角色编辑器.cs) | 编辑器替换特性有直接调用技能与状态工具的路径。仅编辑器复现时先看此处。 |

## 初始化与预热

模组入口通过 `BindMethodWarmup` 绑定[方法预热清单](../../00%20Bootstrap%20启动入口/Registration%20注册装配/EventMethodWarmup_事件方法预热.cs)。在 `FinalizeInit` 中先重建特性路由，再执行预热，最后注册处理器。生成事件的分批路径依赖 `BuiltInOnly` 对实际处理器类型和数量的检查，新增订阅时要覆盖多处理器场景。

## 状态归属

事件总线维护事件处理和索引。持续效果查运行时实例，信件冷却查事件触发系统。

## 修改与回归

新增一种特性效果时核对路由判定和移除分支。分别试自然获取、角色生成、编辑器替换和移除。

**关联导航**　[特性工作器](../../03%20Traits%20特性核心/TraitWorkers%20工作器/README.md) · [特性健康状态运行时](../../03%20Traits%20特性核心/Runtime%20运行时状态/README.md) · [玩法事件、冷却与选择信](../../04%20Systems%20通用玩法系统/EventTriggers%20事件触发/README.md) · [事件计数器](../../04%20Systems%20通用玩法系统/Counters%20计数系统/README.md)
