#nullable enable
using System;

namespace QING_Traits;

/// <summary>
/// 核心缓存宿主清单。按原注册顺序提供最外层宿主，由注册中心递归查找嵌套桥接类。
/// 显式登记让程序集扫描只能返回部分类型时，核心缓存仍可参与读档清理。
/// </summary>
internal static class CacheHostCatalog
{
    /// <summary>
    /// 注册中心首次初始化时调用。行末数字是清理优先级，实际清理由注册中心稳定排序。
    /// 同优先级的缓存按注册顺序清理，新增宿主时保留已有相对顺序。
    /// </summary>
    internal static Type[] CreateHosts() =>
    [
        typeof(QING_Traits.TraitRaritySystem.TraitRarityDefCache),              // 10
        typeof(QING_Traits.PatchSystem.UI.TraitColorCache),                     // 20
        typeof(QING_Traits.Patches.Patch_特性心情统一修正),                      // 25
        typeof(QING_Traits.PatchSystem.UI.PatchManager_UI_界面管理),            // 30 / 30
        typeof(QING_Traits.Qing_TraitManager),                                  // 100
        typeof(QING_Traits.Patches.BodyPartHealthFactorCache),                  // 100
        typeof(QING_Traits.Patches.Patch_CompPowerTrader_PowerOutput),          // 101
        typeof(QING_Traits.TraitAbilityUtility),                                // 103
        typeof(QING_Traits.EventBus.Qing_EventCounterCache),     // 105
        typeof(QING_Traits.Qing_DamageLimiterCache),                            // 106
        typeof(QING_Traits.QING_TraitCache),                                    // 110
        typeof(QING_Traits.CompTraitAttackEffect),                              // 112
        typeof(QING_Traits.BondStageState),                                     // 115
        typeof(QING_Traits.GlobalBondScanCache),                                // 120
        typeof(QING_Traits.ImmunityUtility_免疫工具类),                          // 130
        typeof(QING_Traits.QING_HoverRegistry),                                 // 131
        typeof(QING_Traits.QING_WaterStridingRegistry),                         // 149
        typeof(QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理),      // 132 / 133
        typeof(QING_Traits.DigitalGhostTrait),                                  // 134
        typeof(QING_Traits.DigitalGhost_Efficiency_Patch),                      // 135
        typeof(QING_Traits.ConditionCheckers.PawnRecentlyDamagedChecker),       // 136
        typeof(QING_Traits.DeathEffectTracker),                                 // 137
        typeof(QING_Traits.ExplosionTracker),                                   // 138
        typeof(QING_Traits.HediffComp_ProjectileReflection),                    // 139
        typeof(QING_Traits.Patch_肉仆双生妊娠),                                  // 140
        typeof(QING_Traits.ConditionCheckers.ConditionCheckerUtilities),        // 141
        typeof(QING_Traits.MechanistNetwork_NotificationCache),                 // 142
        typeof(QING_Traits.CompAbilityEffect_SelfClone),                        // 143
        typeof(QING_Traits.TechnicalFusion_EMPImmunityNotify),                  // 144
        typeof(QING_Traits.ConditionCheckers.ConditionCheckerBase),             // 145
        typeof(QING_Traits.ThoughtWorker_WZZY_Silver),                          // 146
        typeof(QING_Traits.TraitSortingPatch),                                  // 150
        typeof(QING_Traits.Utilities.ModDetectionUtility)                       // 200
    ];
}
