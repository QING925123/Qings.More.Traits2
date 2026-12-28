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

## 按成果累计

以下为已有事件计数器组件的字段片段，仍须配置合法的 Self 特性替换奖励。筛选字段见[事件节点](../EventTriggers%20事件触发/README.md)。

~~~xml
<counterType>Trade</counterType>
<maxCount>3000</maxCount>
<tradeResult>
  <measure>Sales</measure>
</tradeResult>
~~~

- Craft 加 craftResult 后按匹配的产出堆数累计，countItems 为 true 时按件数。未配置的旧 Craft 保持原工作计数。
- Trade 在确认实际成交时推进。tradeResult 的 measure 默认 Transactions，另可用 Bought、Sold、Kinds、Purchases、Sales、NetIncome。金额先在一笔内合计再四舍五入到整数，净收入只累计正值，亏损不扣进度。需要按笔触发的事件节点使用默认 Transactions。
- 同一计数器只走一个入口。一次产出或一笔成交最多结算一次，超出阈值的部分不结转。沿用 remainingCount，未新增存档字段。

## 状态归属

组件通过 CompExposeData 保存 remainingCount、startTime、wasAsleep 和 wasDeathresting。查找缓存只用于定位组件。

## 修改与回归

扩展计数类型时同时核对生产者和消费者。验证差一次达标、中途读档、刚好达标以及移除后再触发。

**关联导航**　[奖励执行与目标选择](../Rewards%20奖励系统/README.md) · [条件检测](../Conditions%20条件检测/README.md) · [语义事件与特性增减](../../01%20Foundation%20基础设施/Events%20事件总线/README.md)

## 达标后替换特性

在 `rewards` 中配置一条自身替换。原特性和新特性的等级分别由 `sourceTraitDegree` 和 `traitDegree` 指定，均默认 0。

```xml
<li>
    <rewardType>TraitReplace</rewardType>
    <target>Self</target>
    <sourceTraitDef>QING_WXSS</sourceTraitDef>
    <traitDef>QING_KB_SR</traitDef>
</li>
```

计数器先替换，再按原顺序发放其余奖励。失败时剩余次数停在 0，下次有效事件重试，限时任务仍会到期重置。普通奖励列表按原顺序逐项执行，不自动重试。新旧特性必须能共存且定义不同。已持有目标、等级不符、基因来源、受抑制或强制来源均不替换。内部目标只允许上面的指定组合。
