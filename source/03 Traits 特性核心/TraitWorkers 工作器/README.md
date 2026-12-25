# 特性工作器

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　工作器已编译，但特性增减、伤害或周期回调没有进入。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [TraitWorkerBase_工作器基类.cs](TraitWorkerBase_工作器基类.cs) | 先确认已有回调能否表达需求，再按回调名查真实派发处。 |
| [TraitWorkerForAttribute_工作器标记.cs](TraitWorkerForAttribute_工作器标记.cs) | 检查工作器与特性定义的绑定标记，按 defName 核对目标。 |
| [TraitWorkerRegistry_工作器注册中心.cs](TraitWorkerRegistry_工作器注册中心.cs) | 看 ScanAndRegisterAll、CreateWorkerInstance 和 GetWorker。周期工作器额外看 TryGetTickWorker。 |
| [TraitWorkerDispatch_工作器调度器.cs](TraitWorkerDispatch_工作器调度器.cs) | 特性获得走 OnTraitAdded 和 TryDispatch，最终到 OnAddTrait。移除查 OnTraitRemoved 和 OnRemoveTrait。 |
| [GameComponent_TraitWorkerTicker_工作器Tick驱动.cs](GameComponent_TraitWorkerTicker_工作器Tick驱动.cs) | 查看 DispatchTick、DispatchTickRare 等调用前提。只实现回调还需核对周期登记。 |
| [TraitWorker_DQP_盗窃癖.cs](../../05%20Features%20具体玩法/TraitFeatures%20特性专属机制/TraitWorker_DQP_盗窃癖.cs) | 实际例子用 TraitWorkerFor 绑定 QING_DQP，搜索该名称可找到对应定义。 |

## 状态归属

工作器注册表负责绑定。需要跨存档保留的角色或建筑状态要找到实际序列化者。

## 修改与回归

增加专属行为优先放在具体玩法目录。验证添加一次、移除停止、重新获得和读档后无重复执行。

**关联导航**　[语义事件与特性增减](../../01%20Foundation%20基础设施/Events%20事件总线/README.md) · [缓存与统一调度](../../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)
