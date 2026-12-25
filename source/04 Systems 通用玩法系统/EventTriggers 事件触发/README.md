# 玩法事件、冷却与选择信

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　事件未触发、同一事件重复发奖，或选择信没有候选。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [QING_EventDefs.xml](../../../MoreTraits/1.7/Defs/EventDefs/QING_EventDefs.xml) | 搜 QING.Event.Marriage，对照触发节点 eventKey 和事件定义 key。记录过滤条件、奖励与冷却。 |
| [PatchManager_EventTriggerNodes_节点补丁管理器.cs](PatchManager_EventTriggerNodes_节点补丁管理器.cs) | 查看节点选择原版目标与筛选角色的过程，追到 TryTriggerCore。手写入口可对照职位晋升钩子。 |
| [EventTriggerCenter_事件触发中心.cs](EventTriggerCenter_事件触发中心.cs) | 检查 IsValidEventTarget 和 TryTriggerCore。普通奖励走 ExecuteRewardList，选择信走 TrySendTraitChoiceLetter。各自追到 RecordTriggerState。 |
| [GameComponent_EventTriggerState_事件触发状态.cs](GameComponent_EventTriggerState_事件触发状态.cs) | 用 BuildStateKey 核对状态粒度，检查 CanTriggerByKey 与 HasTriggeredOnceByKey。 |
| [EventTraitChoicesHelper_候选生成器.cs](EventTraitChoicesHelper_候选生成器.cs) | 候选为空时先查生成与过滤，再看弹窗。 |
| [EventTraitLetter_事件信.cs](EventTraitLetter_事件信.cs) | 沿 Create、OpenLetter 和 ExposeData 查选择信及读档恢复。 |

## 状态归属

游戏组件保存 cooldownDict、onceTriggeredSet，信件另存 choices。排查重复发信要比较状态键和记录时机。

## 修改与回归

先复用现有节点类型。分别测试首次、冷却内、冷却结束、候选不足和未处理信件读档。

**关联导航**　[奖励执行与目标选择](../Rewards%20奖励系统/README.md) · [特性池、标签与稀有度](../../03%20Traits%20特性核心/TraitPool%20特性池/README.md) · [语义事件与特性增减](../../01%20Foundation%20基础设施/Events%20事件总线/README.md)
