# 护盾吸收、资源与显示

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　伤害穿透异常、资源扣错、击破后不恢复或只有画面异常。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [QING_ShieldHediffs.xml](../../../MoreTraits/1.7/Defs/HediffDefs/QING_ShieldHediffs.xml) | 从 QING_EnergyShield_ImperialDominion 或具体护盾 defName 定位配置。 |
| [HediffCompProperties_Shield_护盾系统.cs](HediffCompProperties_Shield_护盾系统.cs) | 对照资源类型、消耗和击破配置的默认值。 |
| [HediffComp_Shield_护盾系统.cs](HediffComp_Shield_护盾系统.cs) | 同文件包含 ShieldDamagePatch 和 TryAbsorbDamage。多层吸收时下一层接收上一层改写后的余量。击破查 OnShieldBroken，恢复查 PostTick。 |
| [ShieldResourceStrategyFactory_护盾资源策略工厂.cs](ShieldResourceStrategyFactory_护盾资源策略工厂.cs) | 按资源类型找到具体策略，核对读取、命中消耗和资源不足处理。 |
| [ShieldResourceStrategies_护盾资源策略集合.cs](ShieldResourceStrategies_护盾资源策略集合.cs) | 核实实际读取和扣减的资源对象。 |
| [Gizmo_ShieldBar_护盾HUD.cs](Gizmo_ShieldBar_护盾HUD.cs) | 数值显示异常先比对能量上限和当前资源，世界绘制另查渲染补丁。 |
| [Patch_ShieldRenderer_护盾渲染.cs](Patch_ShieldRenderer_护盾渲染.cs) | 只在视觉异常时从这里反查绘制条件。晶化护盾另有独立组件。 |

## 状态归属

组件保存 currentEnergy、lastDamageTick、shieldBrokenTick 和 shieldEnabled 等字段。使用外部资源时还需追到资源持有者。

## 修改与回归

用相同伤害测试单层、双层、刚好击破和溢出。核对剩余伤害、实际扣费、击破奖励次数和恢复中读档。

**关联导航**　[奖励执行与目标选择](../Rewards%20奖励系统/README.md) · [缓存与统一调度](../../01%20Foundation%20基础设施/Caching%20缓存框架/README.md)
