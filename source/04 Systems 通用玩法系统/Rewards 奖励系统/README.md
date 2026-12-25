# 奖励执行与目标选择

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　触发成功却没发奖励、对象错误或只出现消息。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [TraitRewardDefs_通用奖励定义.cs](TraitRewardDefs_通用奖励定义.cs) | 从配置字段找奖励种类、目标和参数。先记录发起者、持有者、攻击者与地图。 |
| [TraitRewardExecutor_通用奖励执行器.cs](TraitRewardExecutor_通用奖励执行器.cs) | 入口有 ExecuteRewardListSimple、ExecuteRewardListSimpleWithAttacker 和 ExecuteRewardList。检查 ResolveTargets、ResolveNearbyPawns 与 SendNotification。 |
| [TraitRewardExecutor_奖励规格表.cs](TraitRewardExecutor_奖励规格表.cs) | 查 TryGetRewardSpec、RewardExecContext、对应 Handle 方法和 QING_RewardSpecValidator。 |
| [TraitRewardExecutor_基础奖励.cs](TraitRewardExecutor_基础奖励.cs) | 常规奖励查具体执行方法。特性与护盾、状态与控制、仪式与职位、尸体与分裂分别在同目录的分部文件中。 |
| [TraitRewardExecutor_扩展奖励_特性与护盾.cs](TraitRewardExecutor_扩展奖励_特性与护盾.cs) | 特性与护盾的参数传递查这里，再进入具体系统核对最终变化。 |
| [GameComponent_QINGCorpseRiseManager_尸体复苏队列.cs](GameComponent_QINGCorpseRiseManager_尸体复苏队列.cs) | 尸体复苏有延后处理。查 pendingRequests 和读档恢复，避免只检查发起时那一帧。 |

## 状态归属

触发次数和冷却由调用方管理，结算后的实际状态由目标系统维护。发出消息本身不能证明目标状态已改变。

## 修改与回归

新增奖励时同步核查定义、规格、目标解析和执行方法。测试目标为空、地图不可用和多目标，分别观察状态与通知。

**关联导航**　[玩法事件、冷却与选择信](../EventTriggers%20事件触发/README.md) · [事件计数器](../Counters%20计数系统/README.md) · [护盾吸收、资源与显示](../Shield%20护盾系统/README.md)
