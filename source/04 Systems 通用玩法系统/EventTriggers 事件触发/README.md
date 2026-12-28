# 玩法事件、冷却与选择信

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　事件未触发、同一事件重复发奖，或选择信没有候选。

## 制作与交易成果

以下为 QING_EventTriggerNodeDef 内的字段示例。新增节点需填写独立 defName、已注册的 eventKey，使用原有冷却与角色过滤。把相同的 craftResult 或 tradeResult 子树放到事件计数器属性中即可做累计，详见[计数器](../Counters%20计数系统/README.md)。

### CraftResult

制作一堆品质卓越以上的自动手枪，实际配方投入中同时包含钢铁与零部件。

~~~xml
<nodeType>CraftResult</nodeType>
<craftResult>
  <productDef>Gun_Autopistol</productDef>
  <ingredients><li>Steel</li><li>ComponentIndustrial</li></ingredients>
  <minQuality>Excellent</minQuality>
  <minStackCount>1</minStackCount>
</craftResult>
~~~

可选 recipeDef、productDef、madeFrom、productCategory、ingredients、minQuality、maxQuality、minMarketValue、minStackCount。材质检查成品 Stuff，原料列表要求全部出现，允许其他原料。分类用 ThingCategoryDef，市值按单件。要求品质时无品质物品不匹配。仅覆盖 GenRecipe.MakeRecipeProducts 实际枚举的产出，每堆判断一次。建筑完工、机械体孕育及绕开这一流程的模组产出不计入。旧 LegendaryCrafted 节点保持原样。

### TradeResult

一笔交易至少出售 100 份钢铁，钢铁销售额至少 150。

~~~xml
<nodeType>TradeResult</nodeType>
<tradeResult>
  <itemDef>Steel</itemDef>
  <minSold>100</minSold>
  <minSales>150</minSales>
</tradeResult>
~~~

itemDef 与 itemCategory 先筛商品，所有阈值都在筛选结果上判定。minBought、minSold 按件数，minKinds 按不同 ThingDef 去重。minPurchases、minSales 和 minNetIncome 分别约束购买额、销售额和销售减购买的差额。金额取成交前商品报价乘数量之和，排除白银与荣誉货币，不代表最终钱包变化。空交易、失败、赠礼、仅关闭窗口均不触发。旧 TradeCompleted 继续独立运行。

运行 `-Mode Targeted -Probe Results` 可检查模拟结算、延迟枚举和计数分流。游戏内另查 Harmony 顺序、多模组改价、巧夺天工提升品质后的结果和奖励冷却。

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
