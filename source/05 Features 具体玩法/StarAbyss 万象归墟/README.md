# 万象归墟

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　吞噬任务中断、星录丢失、强化不生效或界面不同步。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [QING_StarAbyss_万象归墟.xml](../../../MoreTraits/1.7/Defs/JobDefs/QING_StarAbyss_万象归墟.xml) | 从 QING_StarDevour 找任务驱动。 |
| [StarPowers_星噬强化.cs](StarPowers_星噬强化.cs) | JobDriver_StarDevour 中查预留、距离和 MakeNewToils。强化与化身分别追踪 Upgrade、Transform 和 Hediff_StarAvatar。 |
| [StarArchive_万象星录.cs](StarArchive_万象星录.cs) | StarArchives.FindRecord 定位记录。StarArchive 中搜 Consume、RecordMeal、Upgrade、Switch、Shatter，追踪实际写入。旧记录查 MigrateLegacySlots。 |
| [StarWindow_归墟界面.cs](StarWindow_归墟界面.cs) | 从 DoWindowContents、DrawBranch、DrawSlot 看显示读取和按钮操作。按钮只负责发起操作时继续追到底层写入。 |
| [QING_StarAbyss_万象归墟.xml](../../../MoreTraits/1.7/Defs/HediffDefs/QING_StarAbyss_万象归墟.xml) | 化身状态查 QING_StarAvatar。心情与特效分别在 ThoughtDefs 和 QingEffects 的同名 XML 中。 |

## 状态归属

星录集合通过 qingStarArchives 保存，槽位和角色持有关系还要核对 ExposeData、GetDirectlyHeldThings 和 GetChildHolders。

## 修改与回归

改动前分别记录星录、点数和当前槽位。验证任务中断、切换、破碎恢复与读档后持有物是否一致。

**关联导航**　[特性健康状态运行时](../../03%20Traits%20特性核心/Runtime%20运行时状态/README.md) · [设置入口、保存与生效](../../08%20Settings%20模组设置/README.md)
