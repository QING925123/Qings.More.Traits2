using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QING_Traits.Utilities;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    [HarmonyPatch(typeof(PawnDiedOrDownedThoughtsUtility), "GetThoughts")]
    [QingPatchOwner("Trait")]
    public static class Patch_PawnDiedOrDownedThoughtsUtility_GetThoughts
    {
        // 缓存特性定义 - 设置为只读
        private static readonly TraitDef ltbsTraitDef;
        private static readonly ThoughtDef killedEntityThoughtDef;

        // 静态构造函数初始化缓存
        static Patch_PawnDiedOrDownedThoughtsUtility_GetThoughts()
        {
            ltbsTraitDef = DefDatabase<TraitDef>.GetNamed("QING_LTBS", false);
            killedEntityThoughtDef = DefDatabase<ThoughtDef>.GetNamed("QING_LTBS_KilledEntity", false);
        }

        [HarmonyPostfix]
        public static void Postfix(Pawn victim, DamageInfo? dinfo, PawnDiedOrDownedThoughtsKind thoughtsKind, List<IndividualThoughtToAdd> outIndividualThoughts, List<ThoughtToAddToAll> outAllColonistsThoughts)
        {
            _ = outAllColonistsThoughts;
            // 快速检查特性是否存在
            if (ltbsTraitDef == null || killedEntityThoughtDef == null)
            {
                return;
            }

            // 检查是否是死亡事件
            if (thoughtsKind != PawnDiedOrDownedThoughtsKind.Died || PawnGenerator.IsBeingGenerated(victim))
            {
                return;
            }

            // 检查是否有击杀者 - 使用模式匹配
            if (dinfo?.Instigator is not Pawn killer || killer.Dead || killer.needs?.mood == null || killer.story == null)
            {
                return;
            }

            // 检查击杀者是否拥有灵体捕手特性（使用缓存系统优化）
            if (!QING_TraitCache.HasTrait(killer, "QING_LTBS"))
            {
                return;
            }

            // 检查被击杀者是否是异常实体
            if (!ModDetectionUtility.IsAnomalyActive || (!victim.RaceProps.IsAnomalyEntity && !victim.IsMutant))
            {
                return;
            }

            // 添加击杀实体的心情
            outIndividualThoughts.Add(new IndividualThoughtToAdd(killedEntityThoughtDef, killer, null, 1f, 1f));
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff",
    [
        typeof(Hediff),
        typeof(BodyPartRecord),
        typeof(DamageInfo?),
        typeof(DamageWorker.DamageResult)
    ])]
    [QingPatchOwner("Trait")]
    public static class Patch_Pawn_HealthTracker_AddHediff_LTBS
    {
        // 缓存特性定义 - 设置为只读
        private static readonly TraitDef ltbsTraitDef;

        // 使用 FieldRef 替代 Traverse，性能更好
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> pawnRef =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");

        // 静态构造函数初始化缓存
        static Patch_Pawn_HealthTracker_AddHediff_LTBS()
        {
            ltbsTraitDef = DefDatabase<TraitDef>.GetNamed("QING_LTBS", false);
        }

        [HarmonyPrefix]
        private static bool Prefix(Pawn_HealthTracker __instance, ref Hediff hediff, DamageInfo? dinfo, DamageWorker.DamageResult result)
        {
            // 使用丢弃符号标记未使用的参数
            _ = dinfo;
            _ = result;

            // 快速检查特性是否存在
            if (ltbsTraitDef == null)
            {
                return true;
            }

            // 获取Pawn对象（使用 FieldRef，性能更好）
            Pawn pawn = pawnRef(__instance);

            // 检查是否是金属恐怖植入物
            if (hediff.def.defName == "MetalhorrorImplant")
            {
                // 检查角色是否拥有灵体捕手特性（使用缓存系统优化）
                if (QING_TraitCache.HasTrait(pawn, "QING_LTBS"))
                {
                    // 显示已免疫消息
                    Messages.Message("QING_LTBS_ImmuneMessage".Translate(pawn.LabelShort, pawn), MessageTypeDefOf.PositiveEvent);

                    // 阻止添加金属恐怖植入物
                    return false;
                }
            }

            return true;
        }
    }

    // 移除对Pawn.Tick()的高频补丁，改为在更合适的时机检查
    // 改为在Hediff添加时检查，这样只有在添加金属恐怖植入物时才会调用
    [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff",
    [
        typeof(Hediff),
        typeof(BodyPartRecord),
        typeof(DamageInfo?),
        typeof(DamageWorker.DamageResult)
    ])]
    [QingPatchOwner("Trait")]
    public static class Patch_Pawn_AddHediff_LTBS
    {
        // 缓存定义 - 设置为只读
        private static readonly TraitDef ltbsTraitDef;
        private static readonly HediffDef metalhorrorImplantDef;

        // 使用 FieldRef 替代 Traverse，性能更好
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> pawnRef =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");

        // 静态构造函数初始化缓存
        static Patch_Pawn_AddHediff_LTBS()
        {
            ltbsTraitDef = DefDatabase<TraitDef>.GetNamed("QING_LTBS", false);
            metalhorrorImplantDef = HediffDefOf.MetalhorrorImplant;
        }

        [HarmonyPrefix]
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo, DamageWorker.DamageResult result)
        {
            // 使用丢弃符号标记未使用的参数
            _ = part;
            _ = dinfo;
            _ = result;

            // 快速检查特性是否存在
            if (ltbsTraitDef == null || metalhorrorImplantDef == null)
            {
                return true;
            }

            // 检查是否为金属恐怖植入物
            if (hediff.def != metalhorrorImplantDef)
            {
                return true;
            }

            // 获取Pawn对象（使用 FieldRef，性能更好）
            Pawn pawn = pawnRef(__instance);
            if (pawn?.story?.traits == null)
            {
                return true;
            }

            // 检查是否拥有灵体捕手特性（使用缓存系统优化）
            if (QING_TraitCache.HasTrait(pawn, "QING_LTBS"))
            {
                // 如果拥有灵体捕手特性，阻止添加金属恐怖植入物
                return false;
            }

            return true;
        }
    }
}