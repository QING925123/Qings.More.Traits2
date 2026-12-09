using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 部位血量乘数补丁（V2.0 优化版）
    ///
    /// 核心功能：
    /// 1. 拦截 BodyPartDef.GetMaxHealth，应用部位血量乘数
    /// 2. 同步修改 Pawn_HealthTracker.LethalDamageThreshold（致死伤害阈值）
    ///
    /// 缓存刷新策略：
    /// - 特性变化：使用 Invalidate() 标记失效（懒加载重算），且仅相关特性才触发
    /// - 健康状态变化：使用 Invalidate() 标记失效，且仅相关 hediff 才触发
    /// - 首次访问时自动计算，避免不必要的预计算开销
    ///
    /// 方案 A 门控（降低 BodyPartDef.GetMaxHealth 这个超高频方法的开销）：
    /// - 门控一：BodyPartHealthFactorCache.AnyDefUsesStat —— 全游戏无任何 Def 使用该 stat 时零开销
    /// - 门控二：BodyPartHealthFactorCache.PawnHasAnyRelevantDef —— 角色不带相关特性 / hediff 时短路，
    ///           不再进入 ConditionalWeakTable 查询（动物 / 袭击者 / 机械体等绝大多数单位在此返回）
    /// - 热路径不再做命中率统计打点（TracksStatistics = false）
    ///
    /// 补丁覆盖范围：
    /// - TraitSet.GainTrait / RemoveTrait：特性变化监听
    /// - Pawn_HealthTracker.AddHediff：健康状态添加
    /// - Pawn_HealthTracker.RemoveHediff：健康状态移除
    ///
    /// CE兼容补丁已迁移至 Patch_角色编辑器.cs 统一管理
    /// 
    /// 优化说明：
    /// - 使用 FieldRef 替代 FieldInfo / Traverse，消除装箱开销，提升性能
    /// </summary>
    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class Patch_BodyPartHealthFactor
    {
        // 使用 FieldRef 替代 FieldInfo / Traverse，性能更好，类型安全
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> healthTrackerPawnRef =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");
        private static readonly AccessTools.FieldRef<TraitSet, Pawn> traitSetPawnRef =
            AccessTools.FieldRefAccess<TraitSet, Pawn>("pawn");

        #region 核心补丁

        [HarmonyPatch(typeof(BodyPartDef), "GetMaxHealth")]
        [HarmonyPostfix]
        public static void BodyPartDef_GetMaxHealth_Postfix(Pawn pawn, ref float __result)
        {
            if (__result <= 0f) return;

            if (pawn == null) return;

            // 方案 A 门控一：全游戏没有任何 Def 使用该 stat → 直接返回（最廉价，仅一次 bool 读取）
            if (!BodyPartHealthFactorCache.AnyDefUsesStat) return;

            // 方案 A 门控二：该角色身上没有任何相关特性 / 健康状态 → 直接返回
            // 动物、袭击者、机械体等绝大多数单位都会在这里短路，
            // 不再进入 ConditionalWeakTable 查询与精算逻辑
            if (!BodyPartHealthFactorCache.PawnHasAnyRelevantDef(pawn)) return;

            if (BodyPartHealthFactorCache.TryGetFactor(pawn, out float factor))
            {
                if (factor != 1f)
                {
                    __result *= factor;
                    __result = (float)Math.Floor((double)__result);
                    if (__result < 1f) __result = 1f;
                }
            }
        }

        [HarmonyPatch(typeof(Pawn_HealthTracker), "get_LethalDamageThreshold")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_LethalDamageThreshold_Postfix(Pawn_HealthTracker __instance, ref float __result)
        {
            if (__result <= 0f || __instance == null) return;

            Pawn pawn = healthTrackerPawnRef(__instance);

            if (pawn == null) return;

            // 方案 A 门控：与 GetMaxHealth 保持一致的二级短路，避免无关角色进入缓存查询
            if (!BodyPartHealthFactorCache.AnyDefUsesStat) return;
            if (!BodyPartHealthFactorCache.PawnHasAnyRelevantDef(pawn)) return;

            if (BodyPartHealthFactorCache.TryGetFactor(pawn, out float factor))
            {
                if (factor != 1f) __result *= factor;
            }
        }

        #endregion

        #region 特性变化监听

        /// <summary>
        /// 补丁：特性添加时标记缓存失效
        /// 方案 A：仅当添加的是「相关特性」（degreeData 声明了该 stat）才失效，
        /// 无关特性的增删不改变因子值，跳过可省掉大量无谓的缓存失效操作
        /// </summary>
        [HarmonyPatch(typeof(TraitSet), "GainTrait")]
        [HarmonyPostfix]
        public static void TraitSet_GainTrait_Postfix(TraitSet __instance, Trait trait)
        {
            if (!BodyPartHealthFactorCache.IsRelevantTrait(trait?.def)) return;

            Pawn pawn = traitSetPawnRef(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        /// <summary>
        /// 补丁：特性移除时标记缓存失效
        /// 方案 A：同 GainTrait，仅相关特性才触发失效
        /// </summary>
        [HarmonyPatch(typeof(TraitSet), "RemoveTrait")]
        [HarmonyPostfix]
        public static void TraitSet_RemoveTrait_Postfix(TraitSet __instance, Trait trait)
        {
            if (!BodyPartHealthFactorCache.IsRelevantTrait(trait?.def)) return;

            Pawn pawn = traitSetPawnRef(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        #endregion

        #region 健康状态变化监听

        /// <summary>
        /// 补丁：健康状态添加时标记缓存失效（V2.0新增）
        /// 方案 A：AddHediff 在中弹 / 受伤时是高频调用，仅相关 hediff 才需要失效缓存
        ///
        /// 【AddHediff 上的三个补丁之一，勿再新增】
        /// 本方法是 AddHediff 上仅存的 3 个挂钩点之一（另两个在 PatchManager_Event_事件管理.cs：
        /// 事件总线 Prefix「拦截」、事件计数 Postfix「统计」）。
        /// 2026-11 起所有「要拦截某种 hediff」的需求统一走 Qing_EventSystem.OnHediffAdding，
        /// 不要再往 AddHediff 上加 Prefix。
        /// 优先级定为 First：缓存失效必须早于事件计数，避免订阅者读到过期的部位血量系数。
        /// </summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff",
        [
            typeof(Hediff),
            typeof(BodyPartRecord),
            typeof(DamageInfo?),
            typeof(DamageWorker.DamageResult)
        ])]
        [HarmonyPriority(Priority.First)]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_AddHediff_Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            if (!BodyPartHealthFactorCache.IsRelevantHediff(hediff?.def)) return;

            Pawn pawn = healthTrackerPawnRef(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        /// <summary>
        /// 补丁：健康状态移除时标记缓存失效
        /// 方案 A：同 AddHediff，仅相关 hediff 才触发失效
        /// </summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "RemoveHediff")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_RemoveHediff_Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            if (!BodyPartHealthFactorCache.IsRelevantHediff(hediff?.def)) return;

            Pawn pawn = healthTrackerPawnRef(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        #endregion
    }
}
