using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using System.Text;
using System.Reflection;

namespace QING_Traits
{
    /// <summary>
    /// 技术融合EMP免疫提示节流器
    /// 一次EMP命中会经过多条补丁链路（ReactOnDamage、AddHediff），
    /// 若各处都直接弹字，会出现同一小人同一次命中弹出多条提示的问题。
    /// 这里做「同一个小人 + 短冷却」的节流，保证一次命中只提示一次。
    /// </summary>
    internal static class TechnicalFusion_EMPImmunityNotify
    {
        // 同一小人的提示冷却（30刻 ≈ 0.5秒），足以覆盖一次EMP命中的多条回调
        private const int MoteCooldownTicks = 30;

        // 上一次弹提示的小人与游戏刻
        private static Pawn lastPawn;
        private static int lastTick = -9999;

        /// <summary>
        /// 尝试弹出EMP免疫提示；同一个小人在冷却期内重复调用会被忽略
        /// </summary>
        public static void TryShow(Pawn pawn)
        {
            // 防御性空值检查：没有地图无法确定飘字位置
            if (pawn == null || pawn.Map == null)
            {
                return;
            }

            int now = GenTicks.TicksGame;

            // 同一个小人且仍在冷却期内，直接忽略
            if (pawn == lastPawn && now - lastTick < MoteCooldownTicks)
            {
                return;
            }

            lastPawn = pawn;
            lastTick = now;

            MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "QING.TechnicalFusion.EMPImmunity".Translate(), Color.cyan);
        }
    }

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

        // 使用 FieldRef 替代 FieldInfo，消除装箱开销，性能更好
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> pawnRef =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");

        // 静态构造函数初始化缓存
        static TechnicalFusion_EMPImmunity_Patch()
        {
            // 缓存技术融合特性定义（使用安全查找方式，避免Ideology DLC未安装时崩溃）
            technicalFusionTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_JSRH");

            // 缓存EMP相关的Hediff定义
            empDisabledDef = DefDatabase<HediffDef>.GetNamedSilentFail("EMPDisabled");
            brainShockDef = DefDatabase<HediffDef>.GetNamedSilentFail("BrainShock");
            psychicShockDef = HediffDefOf.PsychicShock;
        }

        /// <summary>
        /// 前缀方法：在添加Hediff前检查是否为EMP相关状态
        /// </summary>
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            try
            {
                // 步骤1：最廉价的过滤，先判断本次添加的Hediff是否属于技术融合要免疫的EMP类状态。
                // 必须放在最前面：对无关Hediff（如其他模组的Hediff_Morgantune）直接放行，
                // 绝不能触发任何全图扫描，否则会在其他模组遍历殖民者列表时重入修改该复用列表，
                // 导致对方抛出 InvalidOperationException: Collection was modified。
                HediffDef def = hediff?.def;
                if (def == null || technicalFusionTraitDef == null)
                {
                    return true;
                }

                bool isEMP = (empDisabledDef != null && def == empDisabledDef)
                          || (brainShockDef != null && def == brainShockDef)
                          || (psychicShockDef != null && def == psychicShockDef);

                if (!isEMP)
                {
                    return true;
                }

                // 步骤2：仅对命中EMP的Hediff，检查目标小人自身是否拥有技术融合特性。
                // 只读取该小人自己的TraitSet，不做全图殖民者遍历，从根源上杜绝集合重入冲突。
                Pawn pawn = pawnRef(__instance);
                if (pawn?.story?.traits == null || !pawn.story.traits.HasTrait(technicalFusionTraitDef))
                {
                    return true;
                }

                // 显示EMP免疫提示（带节流，避免同一次命中弹多条）
                TechnicalFusion_EMPImmunityNotify.TryShow(pawn);

                return false; // 阻止添加Hediff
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
                    // 显示EMP免疫提示（带节流，避免同一次命中弹多条）
                    TechnicalFusion_EMPImmunityNotify.TryShow(pawn);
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

