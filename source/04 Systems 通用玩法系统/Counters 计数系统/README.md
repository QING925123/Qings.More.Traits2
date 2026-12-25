# 事件计数器

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　伤害、击杀或睡眠计数停滞，达标却没发奖励。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [QING_EventCounter.xml](../../../MoreTraits/1.7/Defs/HediffDefs/QING_EventCounter.xml) | 从 QING_Hediff_ShootingCorrection 或目标状态入手，核对计数类型和奖励配置。 |
| [Qing_EventDispatch_事件派发助手.cs](../../01%20Foundation%20基础设施/Events%20事件总线/Qing_EventDispatch_事件派发助手.cs) | 按 NotifyCounter 的调用者追踪事件生产者。先记录接收角色、事件类型和传入数值。 |
| [Qing_EventCounterCache_计数器查找缓存.cs](Qing_EventCounterCache_计数器查找缓存.cs) | 检查角色身上已有组件的查找路径。刚添加或刚移除状态时核对缓存刷新。 |
| [HediffComp_EventCounter_事件计数器.cs](HediffComp_EventCounter_事件计数器.cs) | 看 InitializeCounter、OnEventTriggered 与 TriggerEffects。自然醒相关问题还要查 CompPostTick 与 IsNaturalWake。达标奖励走 ExecuteRewardListSimple。 |

## 状态归属

组件通过 CompExposeData 保存 remainingCount、startTime、wasAsleep 和 wasDeathresting。查找缓存只用于定位组件。

## 修改与回归

扩展计数类型时同时核对生产者和消费者。验证差一次达标、中途读档、刚好达标以及移除后再触发。

**关联导航**　[奖励执行与目标选择](../Rewards%20奖励系统/README.md) · [条件检测](../Conditions%20条件检测/README.md) · [语义事件与特性增减](../../01%20Foundation%20基础设施/Events%20事件总线/README.md)
