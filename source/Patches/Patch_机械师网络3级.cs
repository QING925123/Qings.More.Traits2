using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using System.Text;
using System.Collections.Generic;
using System.Reflection;

namespace QING_Traits
{
    /// <summary>
    /// 机械师网络羁绊 - EMP免疫效果
    /// 当健康状态达到100%时，为所有拥有此状态的殖民者提供EMP免疫
    /// </summary>

    // 用于存储哪些Pawn已经显示过提示
    public static class MechanistNetwork_NotificationCache
    {
        public static HashSet<int> pawnsNotified = [];
        public static HashSet<int> pawnsEverReachedMax = [];
    }

    // 删除MechanistNetworkResonance_EMPTick_Patch类，因为已经有AddHediff补丁在处理EMP免疫
    // 而且Tick补丁是导致高频调用的主要原因
    // 功能已经被MechanistNetworkResonance_EMPAdd_Patch覆盖

    // Hediff添加补丁，阻止EMP状态添加
    [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff", [
        typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)
    ])]
    public static class MechanistNetworkResonance_EMPAdd_Patch
    {
        // 缓存Hediff定义
        private static readonly HediffDef networkResonanceDef;
        private static readonly HediffDef empDisabledDef;
        private static readonly HediffDef brainShockDef;
        private static readonly HediffDef shortCircuitDef;
        private static readonly HediffDef psychicShockDef;

        // 反射字段缓存
        private static readonly FieldInfo pawnField;

        // 上次检查是否有机械师网络状态的游戏刻
        private static int lastNetworkCheckTick = -1;

        // 是否有任何殖民者拥有机械师网络状态
        private static bool hasAnyNetworkResonance = false;

        // 静态构造函数初始化缓存
        static MechanistNetworkResonance_EMPAdd_Patch()
        {
            // 缓存反射字段
            pawnField = typeof(Pawn_HealthTracker).GetField("pawn", BindingFlags.NonPublic | BindingFlags.Instance);

            // 缓存Hediff定义
            networkResonanceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_MechanistNetworkResonance");
            empDisabledDef = DefDatabase<HediffDef>.GetNamedSilentFail("EMPDisabled");
            brainShockDef = DefDatabase<HediffDef>.GetNamedSilentFail("BrainShock");
            shortCircuitDef = DefDatabase<HediffDef>.GetNamedSilentFail("ShortCircuit");
            psychicShockDef = HediffDefOf.PsychicShock;
        }

        /// <summary>
        /// 检查是否有任何殖民者拥有机械师网络状态
        /// </summary>
        private static bool HasAnyNetworkResonance()
        {
            // 每1000刻（约16秒）检查一次
            if (GenTicks.TicksGame < lastNetworkCheckTick + 1000 && lastNetworkCheckTick != -1)
            {
                return hasAnyNetworkResonance;
            }

            lastNetworkCheckTick = GenTicks.TicksGame;
            hasAnyNetworkResonance = false;

            // 检查所有殖民地中的殖民者
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn?.health?.hediffSet != null && networkResonanceDef != null)
                    {
                        var networkResonance = pawn.health.hediffSet.GetFirstHediffOfDef(networkResonanceDef);
                        if (networkResonance != null)
                        {
                            hasAnyNetworkResonance = true;
                            return true;
                        }
                    }
                }
            }

            return hasAnyNetworkResonance;
        }

        /// <summary>
        /// 前缀方法：在添加Hediff前检查是否为EMP相关状态
        /// </summary>
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            try
            {
                // 快速检查：如果没有任何殖民者拥有机械师网络状态，直接返回
                if (!HasAnyNetworkResonance() || networkResonanceDef == null)
                {
                    return true;
                }

                // 快速检查：如果反射字段不可用，直接返回
                if (pawnField == null)
                {
                    return true;
                }

                // 获取Pawn对象（使用缓存的反射字段）
                Pawn pawn = pawnField.GetValue(__instance) as Pawn;
                if (pawn?.health?.hediffSet == null)
                {
                    return true;
                }

                // 检查Pawn是否拥有机械师网络羁绊状态且严重程度达到100%
                Hediff networkResonance = pawn.health.hediffSet.GetFirstHediffOfDef(networkResonanceDef);

                if (networkResonance == null || networkResonance.Severity < 1.0f)
                {
                    return true;
                }

                // 检查是否为EMP相关状态
                bool isEMP = false;

                // 检查EMPDisabled状态（仿生体EMP失效）
                if (empDisabledDef != null && hediff.def == empDisabledDef)
                    isEMP = true;

                // 检查BrainShock状态（脑部冲击）
                if (brainShockDef != null && hediff.def == brainShockDef)
                    isEMP = true;

                // 检查ShortCircuit状态（短路）
                if (shortCircuitDef != null && hediff.def == shortCircuitDef)
                    isEMP = true;

                // 检查PsychicShock状态（心灵冲击）
                if (psychicShockDef != null && hediff.def == psychicShockDef)
                    isEMP = true;

                // 如果是EMP相关状态，阻止添加并显示提示
                if (isEMP)
                {
                    // 显示EMP免疫提示（每次触发EMP时都显示）
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map,
                        "QING.MechanistNetwork.EMPImmunity".Translate(),
                        new Color(0.2f, 0.8f, 1.0f));
                    return false; // 阻止添加Hediff
                }

                return true;
            }
            catch
            {
                // 发生异常时保持原样
                return true;
            }
        }
    }

    // 工具提示补丁，在健康面板显示EMP免疫信息
    [HarmonyPatch(typeof(HealthCardUtility), "GetTooltip")]
    public static class MechanistNetworkResonance_Tooltip_Patch
    {
        // 缓存Hediff定义
        private static readonly HediffDef networkResonanceDef;

        // 静态构造函数初始化缓存
        static MechanistNetworkResonance_Tooltip_Patch()
        {
            networkResonanceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_MechanistNetworkResonance");
        }

        /// <summary>
        /// 后缀方法：在工具提示中添加EMP免疫信息
        /// </summary>
        public static void Postfix(Pawn pawn, ref string __result)
        {
            // 1. 基础检查
            if (pawn?.health?.hediffSet == null || networkResonanceDef == null)
            {
                return;
            }

            // 2. 检查Pawn是否拥有机械师网络羁绊状态且严重程度达到100%
            Hediff networkResonance = pawn.health.hediffSet.GetFirstHediffOfDef(networkResonanceDef);

            if (networkResonance == null || networkResonance.Severity < 1.0f)
            {
                return;
            }

            // 3. 添加EMP免疫说明
            StringBuilder sb = new(__result);
            sb.AppendLine();
            sb.AppendLine();

            // 添加网络羁绊EMP免疫说明
            sb.Append("<color=#33CCFF>" +
                "QING.MechanistNetwork.EMPImmunityTooltip".Translate(
                    networkResonance.LabelCap
                ) + "</color>");

            __result = sb.ToString();
        }
    }

    // 主要补丁：当状态达到100%时给予视觉反馈（只显示一次）
    [HarmonyPatch(typeof(Hediff), "Severity", MethodType.Setter)]
    public static class MechanistNetworkResonance_SeverityChange_Patch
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
            catch
            {
                // 忽略错误
            }
        }
    }

    // 额外补丁：当Pawn死亡或状态移除时清理缓存
    [HarmonyPatch(typeof(Pawn_HealthTracker), "RemoveHediff")]
    public static class MechanistNetworkResonance_HediffRemoved_Patch
    {
        // 缓存Hediff定义
        private static readonly HediffDef networkResonanceDef;

        // 反射字段缓存
        private static readonly FieldInfo pawnField;

        // 静态构造函数初始化缓存
        static MechanistNetworkResonance_HediffRemoved_Patch()
        {
            networkResonanceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_MechanistNetworkResonance");
            pawnField = typeof(Pawn_HealthTracker).GetField("pawn", BindingFlags.NonPublic | BindingFlags.Instance);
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

                // 快速检查：如果反射字段不可用，直接返回
                if (pawnField == null)
                {
                    return;
                }

                if (pawnField.GetValue(__instance) is Pawn pawn)
                {
                    // 从缓存中移除该Pawn的记录
                    MechanistNetwork_NotificationCache.pawnsNotified.Remove(pawn.thingIDNumber);
                    MechanistNetwork_NotificationCache.pawnsEverReachedMax.Remove(pawn.thingIDNumber);
                }
            }
            catch
            {
                // 忽略错误
            }
        }
    }

    // 额外补丁：当Pawn死亡时清理缓存
    [HarmonyPatch(typeof(Pawn), "Kill")]
    public static class MechanistNetworkResonance_PawnDeath_Patch
    {
        public static void Postfix(Pawn __instance)
        {
            try
            {
                // 从缓存中移除死亡Pawn的记录
                MechanistNetwork_NotificationCache.pawnsNotified.Remove(__instance.thingIDNumber);
                MechanistNetwork_NotificationCache.pawnsEverReachedMax.Remove(__instance.thingIDNumber);
            }
            catch
            {
                // 忽略错误
            }
        }
    }

    /// <summary>
    /// 补丁5：阻止EMP伤害触发HediffComp_ReactOnDamage
    /// 这是EMP免疫的主要实现方式
    /// </summary>
    [HarmonyPatch(typeof(HediffComp_ReactOnDamage), "Notify_PawnPostApplyDamage")]
    public static class MechanistNetwork_ReactOnDamage_Patch
    {
        // 缓存Hediff定义
        private static readonly HediffDef networkResonanceDef;

        // 静态构造函数初始化缓存
        static MechanistNetwork_ReactOnDamage_Patch()
        {
            networkResonanceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_MechanistNetworkResonance");
        }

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

                // 快速检查：如果机械师网络羁绊状态定义不存在，直接返回
                if (networkResonanceDef == null)
                {
                    return true;
                }

                // 获取Pawn对象
                Pawn pawn = __instance.parent?.pawn;
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                {
                    return true;
                }

                // 检查Pawn是否拥有机械师网络羁绊状态且严重程度达到100%
                Hediff networkResonance = pawn.health?.hediffSet?.GetFirstHediffOfDef(networkResonanceDef);
                if (networkResonance != null && networkResonance.Severity >= 1.0f)
                {
                    // 显示EMP免疫提示
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map,
                        "QING.MechanistNetwork.EMPImmunity".Translate(),
                        new Color(0.2f, 0.8f, 1.0f));
                    return false; // 阻止HediffComp_ReactOnDamage反应
                }

                return true;
            }
            catch
            {
                // 发生异常时保持原样
                return true;
            }
        }
    }

    /// <summary>
    /// 补丁6：阻止EMP伤害触发眩晕效果
    /// </summary>
    [HarmonyPatch(typeof(StunHandler), "Notify_DamageApplied")]
    public static class MechanistNetwork_StunHandler_Patch
    {
        // 缓存Hediff定义
        private static readonly HediffDef networkResonanceDef;

        // 静态构造函数初始化缓存
        static MechanistNetwork_StunHandler_Patch()
        {
            networkResonanceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_MechanistNetworkResonance");
        }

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

                // 快速检查：如果机械师网络羁绊状态定义不存在，直接返回
                if (networkResonanceDef == null)
                {
                    return;
                }

                // 获取Pawn对象
                if (__instance.parent is not Pawn pawn || pawn.Dead || pawn.Destroyed)
                {
                    return;
                }

                // 检查Pawn是否拥有机械师网络羁绊状态且严重程度达到100%
                Hediff networkResonance = pawn.health?.hediffSet?.GetFirstHediffOfDef(networkResonanceDef);
                if (networkResonance != null && networkResonance.Severity >= 1.0f)
                {
                    // 移除眩晕效果
                    __instance.StopStun();
                }
            }
            catch
            {
                // 忽略错误
            }
        }
    }
}
