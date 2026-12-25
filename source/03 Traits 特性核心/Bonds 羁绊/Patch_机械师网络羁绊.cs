using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using System.Text;
using System.Collections.Generic;
using System.Reflection;
using QING_Traits.PatchSystem;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    /// <summary>
    /// 机械师网络羁绊 - EMP免疫效果
    /// 当健康状态达到100%时，为所有拥有此状态的殖民者提供EMP免疫
    /// </summary>

    // 用于存储哪些Pawn已经显示过提示
    // 架构说明：Pawn死亡时的缓存清理通过补丁管理中心的统一 Postfix 触发
    public static class MechanistNetwork_NotificationCache
    {
        public static HashSet<int> pawnsNotified = [];
        public static HashSet<int> pawnsEverReachedMax = [];

        /// <summary>
        /// 当Pawn死亡时清理相关缓存 - 由补丁管理中心统一调用
        /// </summary>
        public static void OnPawnDeath(Pawn pawn)
        {
            if (pawn == null) return;
            try
            {
                pawnsNotified.Remove(pawn.thingIDNumber);
                pawnsEverReachedMax.Remove(pawn.thingIDNumber);
            }
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
        }

        #region ICacheManager 桥接实现

        /// <summary>
        /// 缓存管理器单例（供 CacheRegistry 通过反射发现）
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "MechanistNetworkNotify";

            public override int ItemCount => pawnsNotified.Count + pawnsEverReachedMax.Count;

            /// <summary>
            /// 作用域：GameState —— 两个集合存的都是 Pawn.thingIDNumber（本存档内唯一）
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：142 —— Pawn 级通知标记，须在羁绊扫描缓存（120）之后清
            /// </summary>
            public override int ClearPriority => 142;

            /// <summary>
            /// 状态存储型：这两个集合是「通知去重记号」，不是缓存查找结果，没有命中率概念
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空机械师网络共鸣的通知去重记号
        ///
        /// 为什么必须清：
        /// 两个集合按 Pawn.thingIDNumber 记录「已推送过共鸣通知」/「曾经达到过满强度」，
        /// 而 thingIDNumber 只在单个存档内唯一 —— 新开一档或读档后，
        /// 新 Pawn 的 ID 会与旧记录重合，导致：
        ///   pawnsNotified 撞号 → 该 Pawn 永远收不到共鸣提示（通知静默失效）；
        ///   pawnsEverReachedMax 撞号 → 该 Pawn 被当成「已经提示过一次」，同样收不到提示。
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// </summary>
        public static void ClearAll()
        {
            pawnsNotified.Clear();
            pawnsEverReachedMax.Clear();
        }
    }

    // 删除MechanistNetworkResonance_EMPTick_Patch类，因为已经有AddHediff补丁在处理EMP免疫
    // 而且Tick补丁是导致高频调用的主要原因
    // 功能已经被MechanistNetworkResonance_EMPAdd_Patch覆盖

    // ── 2026-11 迁移说明 ─────────────────────────────────────────────
    // 原 MechanistNetworkResonance_EMPAdd_Patch 是直接 Harmony 挂钩
    // Pawn_HealthTracker.AddHediff 的 Prefix，现已改为订阅 Qing_EventSystem.OnHediffAdding。
    // 迁移同时修正了过滤顺序：原实现先查羁绊阶级（会遍历全局状态）、后判 hediff 类型；
    // 现改为先做 O(1) 的类型比较，命中后才去查阶级 —— 与 TechnicalFusion_技术融合.cs
    // 里「最廉价的过滤必须放在最前面」的写法保持一致。
    // ─────────────────────────────────────────────────────────────────
    // Hediff添加拦截：机械师网络羁绊达到三级者免疫 EMP 类状态
    [StaticConstructorOnStartup]
    public static class MechanistNetworkResonance_EMPHediffImmunity
    {
        // 缓存Hediff定义
        private static readonly HediffDef networkResonanceDef;
        private static readonly HediffDef empDisabledDef;
        private static readonly HediffDef brainShockDef;
        private static readonly HediffDef shortCircuitDef;
        private static readonly HediffDef psychicShockDef;

        // 羁绊 DefName 常量
        private const string BondDefName = "QING_MechanistNetworkResonance";

        // 静态构造函数初始化缓存
        static MechanistNetworkResonance_EMPHediffImmunity()
        {
            // 缓存Hediff定义
            networkResonanceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_MechanistNetworkResonance");
            empDisabledDef = DefDatabase<HediffDef>.GetNamedSilentFail("EMPDisabled");
            brainShockDef = DefDatabase<HediffDef>.GetNamedSilentFail("BrainShock");
            shortCircuitDef = DefDatabase<HediffDef>.GetNamedSilentFail("ShortCircuit");
            psychicShockDef = HediffDefOf.PsychicShock;

            Qing_PatchManager.Qing_EventSystem.OnHediffAdding += OnHediffAdding;
        }

        /// <summary>
        /// 健康状态添加前回调：机械师网络羁绊达到三级者免疫 EMP 类状态
        /// </summary>
        private static bool? OnHediffAdding(Pawn pawn, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo)
        {
            // 步骤1：最廉价的过滤 —— 本次添加的 Hediff 是否属于本功能要免疫的 EMP 类状态。
            // 必须放在最前面，避免对无关 Hediff 触发后续的阶级查询。
            HediffDef def = hediff?.def;
            if (def == null || networkResonanceDef == null)
            {
                return null;
            }

            bool isEMP = (empDisabledDef != null && def == empDisabledDef)
                      || (brainShockDef != null && def == brainShockDef)
                      || (shortCircuitDef != null && def == shortCircuitDef)
                      || (psychicShockDef != null && def == psychicShockDef);

            if (!isEMP)
            {
                return null;
            }

            try
            {
                if (pawn == null)
                {
                    return null;
                }

                // 步骤2：全局快速检查 —— 全图没有任何人达到三级时不必逐人判
                if (!BondStageState.IsSeverityAtLeast(BondDefName, 1.0f))
                {
                    return null;
                }

                // 步骤3：确认该 Pawn 自身达到三级
                if (!BondStageState.IsSeverityAtLeastOnPawn(pawn, BondDefName, 1.0f))
                {
                    return null;
                }

                // 显示EMP免疫提示（每次触发EMP时都显示）
                MoteMaker.ThrowText(pawn.DrawPos, pawn.Map,
                    "QING.MechanistNetwork.EMPImmunity".Translate(),
                    new Color(0.2f, 0.8f, 1.0f));
                return false; // 阻止添加Hediff
            }
            catch (System.Exception ex)
            {
                // 能走到这里说明「本次添加的确实是 EMP 类状态」，判定失败时按保守策略拦截
                LogUtil.Error($"机械师网络EMP免疫判定异常，已按保守策略拦截本次 {def.defName}: {ex}");
                return false;
            }
        }
    }

    // 工具提示补丁，在健康面板显示EMP免疫信息
    [HarmonyPatch(typeof(HealthCardUtility), "GetTooltip")]
    [QingPatchOwner("Hediff")]
    internal static class MechanistNetworkResonance_Tooltip_Patch
    {
        // 羁绊 DefName 常量
        private const string BondDefName = "QING_MechanistNetworkResonance";

        /// <summary>
        /// 后缀方法：在工具提示中添加EMP免疫信息
        /// </summary>
        public static void Postfix(Pawn pawn, ref string __result)
        {
            // 1. 基础检查
            if (pawn == null)
            {
                return;
            }

            // 2. 通过全局状态检查该Pawn是否达到三级
            if (!BondStageState.IsSeverityAtLeastOnPawn(pawn, BondDefName, 1.0f))
            {
                return;
            }

            // 3. 添加EMP免疫说明
            StringBuilder sb = new(__result);
            sb.AppendLine();
            sb.AppendLine();

            // 添加网络羁绊EMP免疫说明
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail(BondDefName);
            // 1.7 陷阱：Translate() 返回 TaggedString，"string + TaggedString" 会先把整串转成
            // TaggedString，再在 Append(string) 的重载里触发 op_Implicit → StripTags()，
            // 把刚加上的 <color> 一起剥掉（IL 实证：op_Implicit 紧跟 Append(string)）。
            // 显式 ToString() 让表达式退化为纯 string 拼接，标签才能保留。
            sb.Append("<color=#33CCFF>" +
                "QING.MechanistNetwork.EMPImmunityTooltip".Translate(
                    def?.LabelCap ?? "Mechanist Network"
                ).ToString() + "</color>");

            __result = sb.ToString();
        }
    }

    // 主要补丁：当状态达到100%时给予视觉反馈（只显示一次）
    [HarmonyPatch(typeof(Hediff), "Severity", MethodType.Setter)]
    [QingPatchOwner("Hediff")]
    internal static class MechanistNetworkResonance_SeverityChange_Patch
    {
        // 缓存Hediff定义
        private static readonly HediffDef networkResonanceDef;

        // 静态构造函数初始化缓存
        static MechanistNetworkResonance_SeverityChange_Patch()
        {
            networkResonanceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_MechanistNetworkResonance");
        }

        /// <summary>
        /// 后缀方法：当严重程度达到100%时显示提示（只显示一次）
        /// </summary>
        public static void Postfix(Hediff __instance)
        {
            try
            {
                // 快速检查：如果不是机械师网络羁绊，直接返回
                if (networkResonanceDef == null || __instance.def != networkResonanceDef)
                {
                    return;
                }

                Pawn pawn = __instance.pawn;
                if (pawn == null || pawn.Map == null)
                {
                    return;
                }

                int pawnId = pawn.thingIDNumber;

                // 当达到100%时，检查是否已经显示过提示
                if (__instance.Severity >= 1.0f)
                {
                    // 如果该Pawn从未达到过100%，则显示提示并记录
                    if (!MechanistNetwork_NotificationCache.pawnsEverReachedMax.Contains(pawnId))
                    {
                        MechanistNetwork_NotificationCache.pawnsEverReachedMax.Add(pawnId);
                        MechanistNetwork_NotificationCache.pawnsNotified.Add(pawnId);

                        // 显示网络最大化提示（只显示一次）
                        MoteMaker.ThrowText(pawn.DrawPos, pawn.Map,
                            "QING.MechanistNetwork.MaxLevel".Translate(),
                            new Color(0.2f, 0.8f, 1.0f));
                    }
                }
                else if (__instance.Severity < 1.0f)
                {
                    // 如果严重程度下降到100%以下，只移除通知缓存
                    // 但保留"曾经达到过100%"的标记，防止再次显示提示
                    MechanistNetwork_NotificationCache.pawnsNotified.Remove(pawnId);
                    // 注意：不移除 pawnsEverReachedMax，确保只显示一次
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                // 忽略错误
            }
        }
    }

    // 额外补丁：当Pawn死亡或状态移除时清理缓存
    [HarmonyPatch(typeof(Pawn_HealthTracker), "RemoveHediff")]
    [QingPatchOwner("Hediff")]
    internal static class MechanistNetworkResonance_HediffRemoved_Patch
    {
        // 缓存Hediff定义
        private static readonly HediffDef networkResonanceDef;

        // 使用 FieldRef 替代 FieldInfo，性能更好
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> pawnRef =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");

        // 静态构造函数初始化缓存
        static MechanistNetworkResonance_HediffRemoved_Patch()
        {
            networkResonanceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_MechanistNetworkResonance");
        }

        public static void Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            try
            {
                // 快速检查：如果不是机械师网络羁绊状态，直接返回
                if (networkResonanceDef == null || hediff.def != networkResonanceDef)
                {
                    return;
                }

                Pawn pawn = pawnRef(__instance);
                if (pawn != null)
                {
                    // 从缓存中移除该Pawn的记录
                    MechanistNetwork_NotificationCache.pawnsNotified.Remove(pawn.thingIDNumber);
                    MechanistNetwork_NotificationCache.pawnsEverReachedMax.Remove(pawn.thingIDNumber);
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                // 忽略错误
            }
        }
    }

    /// <summary>
    /// 补丁5：阻止EMP伤害触发HediffComp_ReactOnDamage
    /// 这是EMP免疫的主要实现方式
    /// </summary>
    [HarmonyPatch(typeof(HediffComp_ReactOnDamage), "Notify_PawnPostApplyDamage")]
    [QingPatchOwner("Hediff")]
    internal static class MechanistNetwork_ReactOnDamage_Patch
    {
        // 羁绊 DefName 常量
        private const string BondDefName = "QING_MechanistNetworkResonance";

        /// <summary>
        /// 前缀方法：在HediffComp_ReactOnDamage反应前检查是否为EMP伤害
        /// </summary>
        public static bool Prefix(HediffComp_ReactOnDamage __instance, DamageInfo dinfo)
        {
            try
            {
                // 快速检查：如果不是EMP伤害，直接返回
                if (dinfo.Def != DamageDefOf.EMP)
                {
                    return true;
                }

                // 获取Pawn对象
                Pawn pawn = __instance.parent?.pawn;
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                {
                    return true;
                }

                // 通过全局状态检查该Pawn是否达到三级
                if (BondStageState.IsSeverityAtLeastOnPawn(pawn, BondDefName, 1.0f))
                {
                    // 显示EMP免疫提示
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map,
                        "QING.MechanistNetwork.EMPImmunity".Translate(),
                        new Color(0.2f, 0.8f, 1.0f));
                    return false; // 阻止HediffComp_ReactOnDamage反应
                }

                return true;
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                // 发生异常时保持原样
                return true;
            }
        }
    }

    /// <summary>
    /// 补丁6：阻止EMP伤害触发眩晕效果
    /// </summary>
    [HarmonyPatch(typeof(StunHandler), "Notify_DamageApplied")]
    [QingPatchOwner("Hediff")]
    internal static class MechanistNetwork_StunHandler_Patch
    {
        // 羁绊 DefName 常量
        private const string BondDefName = "QING_MechanistNetworkResonance";

        /// <summary>
        /// 后缀方法：在眩晕效果应用后检查是否需要移除
        /// </summary>
        public static void Postfix(StunHandler __instance, DamageInfo dinfo)
        {
            try
            {
                // 快速检查：如果不是EMP伤害，直接返回
                if (dinfo.Def != DamageDefOf.EMP)
                {
                    return;
                }

                // 获取Pawn对象
                if (__instance.parent is not Pawn pawn || pawn.Dead || pawn.Destroyed)
                {
                    return;
                }

                // 通过全局状态检查该Pawn是否达到三级
                if (BondStageState.IsSeverityAtLeastOnPawn(pawn, BondDefName, 1.0f))
                {
                    // 移除眩晕效果
                    __instance.StopStun();
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                // 忽略错误
            }
        }
    }
}
