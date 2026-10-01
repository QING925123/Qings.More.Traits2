using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace QING_Traits
{
    [StaticConstructorOnStartup]
    public static class DeathCyclePatcher
    {
        private static readonly string NoTraitsAvailableKey = "QING.DeathCycle.NoTraitsAvailable";
        private static readonly string TraitGainedKey = "QING.DeathCycle.TraitGained";

        static DeathCyclePatcher()
        {
            var harmony = new Harmony("QING.DeathCycle");

            harmony.Patch(
                original: AccessTools.Method(typeof(Pawn), nameof(Pawn.Destroy)),
                prefix: new HarmonyMethod(typeof(DeathCyclePatcher), nameof(HandlePawnDestroy))
            );

            harmony.Patch(
                original: AccessTools.Method(typeof(Pawn), nameof(Pawn.PreApplyDamage)),
                postfix: new HarmonyMethod(typeof(DeathCyclePatcher), nameof(Pawn_PreApplyDamage_Postfix))
            );
        }

        private static void HandlePawnDestroy(Pawn __instance, DestroyMode mode)
        {
            _ = mode;

            try
            {
                if (__instance == null) return;
                if (__instance.Destroyed) return;
                if (!__instance.RaceProps.Humanlike) return;
                if (!QING_TraitCache.HasTrait(__instance, "QING_SJXH")) return;

                ProcessDeathCycle(__instance);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING.DeathCycle] HandlePawnDestroy处理出错: {ex}");
            }
        }

        private static void HandleCorpseSpawn(Corpse __instance, bool respawningAfterLoad)
        {
            try
            {
                if (__instance == null) return;
                if (respawningAfterLoad) return;

                var innerPawn = __instance.InnerPawn;
                if (innerPawn == null) return;
                if (!innerPawn.RaceProps.Humanlike) return;
                if (!QING_TraitCache.HasTrait(innerPawn, "QING_SJXH")) return;

                ProcessDeathCycle(innerPawn);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING.DeathCycle] Corpse.SpawnSetup处理出错: {ex}");
            }
        }

        private static void HandleDeathCycle(Pawn __instance)
        {
            try
            {
                if (__instance == null) return;
                if (!__instance.RaceProps.Humanlike) return;
                if (__instance.Map == null) return;
                if (!QING_TraitCache.HasTrait(__instance, "QING_SJXH")) return;

                ProcessDeathCycle(__instance);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING.DeathCycle] Pawn.Kill处理出错: {ex}");
            }
        }

        private static void Pawn_PreApplyDamage_Postfix(Pawn __instance, ref DamageInfo dinfo)
        {
            _ = dinfo;

            try
            {
                if (__instance == null) return;
                if (!__instance.RaceProps.Humanlike) return;
                if (!QING_TraitCache.HasTrait(__instance, "QING_SJXH")) return;

                if (__instance.Dead)
                {
                    ProcessDeathCycle(__instance);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING.DeathCycle] PreApplyDamage处理出错: {ex}");
            }
        }

        private static void ProcessDeathCycle(Pawn pawn)
        {
            if (pawn == null) return;
            if (!pawn.RaceProps.Humanlike) return;
            if (!QING_TraitCache.HasTrait(pawn, "QING_SJXH")) return;

            var possibleTraits = DefDatabase<TraitDef>.AllDefsListForReading
                .Where(t =>
                    t != TraitDef.Named("QING_SJXH") &&
                    !pawn.story.traits.HasTrait(t) &&
                    t.degreeDatas != null && t.degreeDatas.Count > 0 &&
                    // 额外过滤：排除空白特性（defName以QING_KB_开头）
                    !t.defName.StartsWith("QING_KB_"))
                .ToList();

            // 过滤：只选择至少有一个等级commonality>0的特性
            possibleTraits = [.. possibleTraits.Where(t => t.degreeDatas.Any(d => d.commonality > 0))];

            if (!possibleTraits.Any())
            {
                Messages.Message(
                    NoTraitsAvailableKey.Translate(pawn.LabelShort),
                    pawn,
                    MessageTypeDefOf.NeutralEvent
                );
                return;
            }

            // 使用联机兼容的确定性随机选择，确保联机同步
            var newTrait = MPSafeRandom.SelectFromList(possibleTraits, pawn, "DeathCycle_Trait");

            int degree = 0;
            string traitDisplayName = newTrait.LabelCap;

            if (newTrait.degreeDatas != null && newTrait.degreeDatas.Count > 0)
            {
                // 过滤：只选择commonality>0的等级，避免选择特殊特性
                var validDegreeDatas = newTrait.degreeDatas.Where(d => d.commonality > 0).ToList();
                
                if (validDegreeDatas.Count > 0)
                {
                    // 使用联机兼容的确定性随机选择，确保联机同步
                    var degreeData = MPSafeRandom.SelectFromList(validDegreeDatas, pawn, "DeathCycle_Degree");
                    degree = degreeData.degree;

                    var tempTrait = new Trait(newTrait, degree);
                    traitDisplayName = tempTrait.LabelCap;
                }
                else
                {
                    // 如果没有有效的等级（所有等级commonality=0），使用默认等级0
                    degree = 0;
                    traitDisplayName = newTrait.LabelCap;
                }
            }

            var trait = new Trait(newTrait, degree);
            
            pawn.story.traits.GainTrait(trait, false);

            if (degree != 0)
            {
                Messages.Message(
                    "QING.DeathCycle.TraitGainedWithDegree".Translate(
                        pawn.LabelShort,
                        traitDisplayName,
                        degree.ToString()
                    ),
                    pawn,
                    MessageTypeDefOf.NeutralEvent
                );
            }
            else
            {
                Messages.Message(
                    TraitGainedKey.Translate(
                        pawn.LabelShort,
                        traitDisplayName
                    ),
                    pawn,
                    MessageTypeDefOf.NeutralEvent
                );
            }
        }
    }
}
