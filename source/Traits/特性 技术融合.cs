using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using System.Text;
using System.Reflection;

namespace QING_Traits
{
    /// <summary>
    /// 技术融合特性 - EMP免疫补丁
    /// 为拥有技术融合特性的殖民者提供仿生体EMP免疫功能
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff", [
        typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)
    ])]
    public static class TechnicalFusion_EMPImmunity_Patch
    {
        // 缓存EMP相关的Hediff定义
        private static readonly HediffDef empDisabledDef;
        private static readonly HediffDef brainShockDef;
        private static readonly HediffDef psychicShockDef;

        // 缓存技术融合特性定义
        private static readonly TraitDef technicalFusionTraitDef;

        // 反射字段缓存
        private static readonly FieldInfo pawnField;

        // 上次检查是否有技术融合特性的游戏刻
        private static int lastTechnicalFusionCheckTick = -1;

        // 是否有任何殖民者拥有技术融合特性
        private static bool hasAnyTechnicalFusion = false;

        // 静态构造函数初始化缓存
        static TechnicalFusion_EMPImmunity_Patch()
        {
            // 缓存反射字段
            pawnField = typeof(Pawn_HealthTracker).GetField("pawn", BindingFlags.NonPublic | BindingFlags.Instance);

            // 缓存技术融合特性定义（使用安全查找方式，避免Ideology DLC未安装时崩溃）
            technicalFusionTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_JSRH");

            // 缓存EMP相关的Hediff定义
            empDisabledDef = DefDatabase<HediffDef>.GetNamedSilentFail("EMPDisabled");
            brainShockDef = DefDatabase<HediffDef>.GetNamedSilentFail("BrainShock");
            psychicShockDef = HediffDefOf.PsychicShock;
        }

        /// <summary>
        /// 检查是否有任何殖民者拥有技术融合特性
        /// </summary>
        private static bool HasAnyTechnicalFusionTrait()
        {
            // 每1000刻（约16秒）检查一次
            if (GenTicks.TicksGame < lastTechnicalFusionCheckTick + 1000 && lastTechnicalFusionCheckTick != -1)
            {
                return hasAnyTechnicalFusion;
            }

            lastTechnicalFusionCheckTick = GenTicks.TicksGame;
            hasAnyTechnicalFusion = false;

            // 检查所有殖民地中的殖民者
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn?.story?.traits != null && technicalFusionTraitDef != null && pawn.story.traits.HasTrait(technicalFusionTraitDef))
                    {
                        hasAnyTechnicalFusion = true;
                        return true;
                    }
                }
            }

            return hasAnyTechnicalFusion;
        }

        /// <summary>
        /// 前缀方法：在添加Hediff前检查是否为EMP相关状态
        /// </summary>
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            try
            {
                // 快速检查：如果没有任何殖民者拥有技术融合特性，直接返回
                if (!HasAnyTechnicalFusionTrait() || technicalFusionTraitDef == null)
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
                if (pawn?.story?.traits == null)
                {
                    return true;
                }

                // 检查是否拥有技术融合特性
                if (!pawn.story.traits.HasTrait(technicalFusionTraitDef))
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

                // 检查PsychicShock状态（心灵冲击）
                if (psychicShockDef != null && hediff.def == psychicShockDef)
                    isEMP = true;

                // 如果是EMP相关状态，阻止添加并显示提示
                if (isEMP)
                {
                    // 显示EMP免疫提示
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "QING.TechnicalFusion.EMPImmunity".Translate(), Color.cyan);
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

    /// <summary>
    /// 技术融合特性 - 仿生体EMP免疫工具提示补丁
    /// 在健康面板中显示EMP免疫信息
    /// </summary>
    [HarmonyPatch(typeof(HealthCardUtility), "GetTooltip")]
    public static class TechnicalFusion_Tooltip_Patch
    {
        // 缓存技术融合特性定义
        private static readonly TraitDef technicalFusionTraitDef;

        // 静态构造函数初始化缓存
        static TechnicalFusion_Tooltip_Patch()
        {
            // 缓存技术融合特性定义（使用安全查找方式，避免Ideology DLC未安装时崩溃）
            technicalFusionTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_JSRH");
        }

        /// <summary>
        /// 后缀方法：在工具提示中添加EMP免疫信息
        /// </summary>
        public static void Postfix(Pawn pawn, BodyPartRecord part, ref string __result)
        {
            // 1. 基础检查
            if (pawn?.story?.traits == null || technicalFusionTraitDef == null)
            {
                return;
            }

            // 2. 检查是否拥有技术融合特性
            if (!pawn.story.traits.HasTrait(technicalFusionTraitDef))
            {
                return;
            }

            // 3. 检查该部位是否有仿生体
            bool isBionic = false;
            if (pawn.health != null && pawn.health.hediffSet != null)
            {
                var hediffs = pawn.health.hediffSet.hediffs;
                for (int i = 0; i < hediffs.Count; i++)
                {
                    var h = hediffs[i];
                    if (h.Part == part && h.def.countsAsAddedPartOrImplant)
                    {
                        isBionic = true;
                        break;
                    }
                }
            }

            // 4. 如果是仿生体，添加EMP免疫说明
            if (isBionic)
            {
                StringBuilder sb = new(__result);
                sb.AppendLine();
                sb.AppendLine();
                // 添加EMP免疫说明文字
                sb.Append("<color=#00FF00>" + "QING.TechnicalFusion.EMPImmuneTooltip".Translate() + "</color>");
                __result = sb.ToString();
            }
        }
    }

    // 删除TechnicalFusion_EMPTick_Patch类，因为已经有AddHediff补丁在处理EMP免疫
    // 而且Tick补丁是导致高频调用的主要原因
    // 功能已经被TechnicalFusion_EMPImmunity_Patch覆盖

    /// <summary>
    /// 补丁3：阻止EMP伤害触发HediffComp_ReactOnDamage
    /// 这是EMP免疫的主要实现方式
    /// </summary>
    [HarmonyPatch(typeof(HediffComp_ReactOnDamage), "Notify_PawnPostApplyDamage")]
    public static class TechnicalFusion_ReactOnDamage_Patch
    {
        // 缓存技术融合特性定义
        private static readonly TraitDef technicalFusionTraitDef;

        // 静态构造函数初始化缓存
        static TechnicalFusion_ReactOnDamage_Patch()
        {
            technicalFusionTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_JSRH");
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

                // 快速检查：如果技术融合特性定义不存在，直接返回
                if (technicalFusionTraitDef == null)
                {
                    return true;
                }

                // 获取Pawn对象
                Pawn pawn = __instance.parent?.pawn;
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                {
                    return true;
                }

                // 检查是否拥有技术融合特性
                if (pawn.story?.traits != null && pawn.story.traits.HasTrait(technicalFusionTraitDef))
                {
                    // 显示EMP免疫提示
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "QING.TechnicalFusion.EMPImmunity".Translate(), Color.cyan);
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
    /// 补丁4：阻止EMP伤害触发眩晕效果
    /// </summary>
    [HarmonyPatch(typeof(StunHandler), "Notify_DamageApplied")]
    public static class TechnicalFusion_StunHandler_Patch
    {
        // 缓存技术融合特性定义
        private static readonly TraitDef technicalFusionTraitDef;

        // 静态构造函数初始化缓存
        static TechnicalFusion_StunHandler_Patch()
        {
            technicalFusionTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_JSRH");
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

                // 快速检查：如果技术融合特性定义不存在，直接返回
                if (technicalFusionTraitDef == null)
                {
                    return;
                }

                // 获取Pawn对象
                if (__instance.parent is not Pawn pawn || pawn.Dead || pawn.Destroyed)
                {
                    return;
                }

                // 检查是否拥有技术融合特性
                if (pawn.story?.traits != null && pawn.story.traits.HasTrait(technicalFusionTraitDef))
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

