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
            try
            {
                LogUtil.Message($"[QING.DeathCycle] HandlePawnDestroy 开始 - Pawn: {__instance?.LabelShort ?? "null"}, mode: {mode}");
                
                if (__instance == null) return;
                if (__instance.Destroyed) return;
                if (!__instance.RaceProps.Humanlike) return;
                if (!QING_TraitCache.HasTrait(__instance, "QING_SJXH")) return;

                // 强制处理，移除已处理检查
                LogUtil.Message($"[QING.DeathCycle] HandlePawnDestroy - 处理: {__instance.LabelShort}");
                ProcessDeathCycle(__instance);
                LogUtil.Message($"[QING.DeathCycle] HandlePawnDestroy - 处理完成: {__instance.LabelShort}");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING.DeathCycle] HandlePawnDestroy处理出错: {ex}");
            }
        }

        private static void HandleCorpseSpawn(Corpse __instance, bool respawningAfterLoad)
        {
            try
            {
                LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup 开始 - respawningAfterLoad: {respawningAfterLoad}");
                
                if (__instance == null)
                {
                    LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup - __instance 为null");
                    return;
                }
                if (respawningAfterLoad)
                {
                    LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup - 存档加载，跳过");
                    return;
                }

                var innerPawn = __instance.InnerPawn;
                LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup - InnerPawn: {innerPawn?.LabelShort ?? "null"}");
                
                if (innerPawn == null)
                {
                    LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup - InnerPawn 为null");
                    return;
                }
                if (!innerPawn.RaceProps.Humanlike)
                {
                    LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup - 不是人类");
                    return;
                }
                
                LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup - story: {innerPawn.story != null}, traits: {innerPawn.story?.traits != null}");
                
                if (!QING_TraitCache.HasTrait(innerPawn, "QING_SJXH"))
                {
                    LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup - 没有死境循环特性");
                    return;
                }

                // 强制处理，移除已处理检查
                LogUtil.Message($"[QING.DeathCycle] Corpse.SpawnSetup - 处理: {innerPawn.LabelShort}");
                ProcessDeathCycle(innerPawn);
            }
            catch (Exception ex)
            {
                Log.Error($"[QING.DeathCycle] Corpse.SpawnSetup处理出错: {ex}");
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

                // 强制处理，移除已处理检查
                LogUtil.Message($"[QING.DeathCycle] Pawn.Kill - 处理: {__instance.LabelShort}");
                ProcessDeathCycle(__instance);
            }
            catch (Exception ex)
            {
                Log.Error($"[QING.DeathCycle] Pawn.Kill处理出错: {ex}");
            }
        }

        private static void Pawn_PreApplyDamage_Postfix(Pawn __instance, ref DamageInfo dinfo)
        {
            try
            {
                if (__instance == null) return;
                if (!__instance.RaceProps.Humanlike) return;
                if (!QING_TraitCache.HasTrait(__instance, "QING_SJXH")) return;

                if (__instance.Dead)
                {
                    // 强制处理，移除已处理检查
                    LogUtil.Message($"[QING.DeathCycle] PreApplyDamage - 处理: {__instance.LabelShort}, 伤害来源: {dinfo.Def?.label ?? "未知"}");
                    ProcessDeathCycle(__instance);
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[QING.DeathCycle] PreApplyDamage处理出错: {ex}");
            }
        }

        private static void ProcessDeathCycle(Pawn pawn)
        {
            LogUtil.Message($"[QING.DeathCycle] ProcessDeathCycle 开始 - Pawn: {pawn?.LabelShort ?? "null"}");
            
            if (pawn == null) return;
            if (!pawn.RaceProps.Humanlike) return;
            if (!QING_TraitCache.HasTrait(pawn, "QING_SJXH")) return;

            LogUtil.Message($"[QING.DeathCycle] ProcessDeathCycle - 当前特性数量: {pawn.story.traits.allTraits.Count}");

            var possibleTraits = DefDatabase<TraitDef>.AllDefsListForReading
                .Where(t =>
                    t != TraitDef.Named("QING_SJXH") &&
                    !pawn.story.traits.HasTrait(t) &&
                    t.degreeDatas != null && t.degreeDatas.Count > 0)
                .ToList();

            possibleTraits = [.. possibleTraits.Where(t => t.degreeDatas.Any(d => d.commonality > 0))];

            LogUtil.Message($"[QING.DeathCycle] ProcessDeathCycle - 可用特性数量: {possibleTraits.Count}");

            if (!possibleTraits.Any())
            {
                LogUtil.Message($"[QING.DeathCycle] ProcessDeathCycle - 没有可用特性");
                Messages.Message(
                    NoTraitsAvailableKey.Translate(pawn.LabelShort),
                    pawn,
                    MessageTypeDefOf.NeutralEvent
                );
                return;
            }

            var newTrait = possibleTraits.RandomElement();

            int degree = 0;
            string traitDisplayName = newTrait.LabelCap;

            if (newTrait.degreeDatas != null && newTrait.degreeDatas.Count > 0)
            {
                var degreeData = newTrait.degreeDatas.RandomElement();
                degree = degreeData.degree;

                var tempTrait = new Trait(newTrait, degree);
                traitDisplayName = tempTrait.LabelCap;
            }

            LogUtil.Message($"[QING.DeathCycle] ProcessDeathCycle - 添加特性: {newTrait.defName}, degree: {degree}");

            var trait = new Trait(newTrait, degree);
            
            pawn.story.traits.GainTrait(trait, false);

            LogUtil.Message($"[QING.DeathCycle] ProcessDeathCycle - 特性添加后数量: {pawn.story.traits.allTraits.Count}");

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
