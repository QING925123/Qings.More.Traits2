using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.Storytellers
{
    [HarmonyPatch(typeof(Game), "FinalizeInit")]
    public static class Patch_Game_FinalizeInit
    {
        [HarmonyPostfix]
        public static void FinalizeInitPostfix()
        {
            if (Current.Game?.storyteller?.def?.defName == "QING_Storyteller_QingMing")
            {
                var gameComponent = Current.Game.GetComponent<GameComponent_QingMing>();
                if (gameComponent != null)
                {
                    gameComponent.InitializeAdaptationPeriod();
                }
            }
        }
    }

    [HarmonyPatch(typeof(StockGenerator), "RandomCountOf")]
    public static class Patch_StockGenerator_RandomCountOf
    {
        [HarmonyPostfix]
        public static void RandomCountOfPostfix(StockGenerator __instance, ref int __result, ThingDef def)
        {
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            if (__instance.trader == null)
                return;

            if (__instance.trader.defName.ToLower().Contains("neolithic"))
                return;

            if (def == ThingDefOf.Silver)
            {
                __result = (int)(__result * 3.0);
            }
            else
            {
                __result = (int)(__result * 3.0);
            }
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_TraderCaravanArrival), "CanFireNowSub")]
    public static class Patch_IncidentWorker_TraderCaravanArrival_CanFireNowSub
    {
        [HarmonyPostfix]
        public static void CanFireNowSubPostfix(IncidentParms parms, ref bool __result)
        {
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            Map map = parms.target as Map;
            if (map == null)
                return;

            var gameComp = Current.Game.GetComponent<GameComponent_QingMing>();
            if (gameComp == null)
                return;

            int currentDay = GenDate.DaysPassed;
            int daysSinceLastCaravan = currentDay - gameComp.lastCaravanDay;

            if (daysSinceLastCaravan >= 5)
            {
                __result = true;
            }
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_TraderCaravanArrival), "TryExecuteWorker")]
    public static class Patch_IncidentWorker_TraderCaravanArrival_TryExecuteWorker
    {
        [HarmonyPostfix]
        public static void TryExecuteWorkerPostfix(IncidentParms parms, ref bool __result)
        {
            if (!__result)
                return;

            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            Map map = parms.target as Map;
            if (map == null)
                return;

            var gameComp = Current.Game.GetComponent<GameComponent_QingMing>();
            if (gameComp != null)
            {
                gameComp.lastCaravanDay = GenDate.DaysPassed;
            }

            if (Rand.Value < 0.2f)
            {
                TriggerSpecialCaravan(map);
            }
        }

        private static void TriggerSpecialCaravan(Map map)
        {
            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail("QING_Incident_SpecialCaravan");
            if (incidentDef != null)
            {
                IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
                incidentDef.Worker.TryExecute(parms);
            }
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_Disease), "CanFireNowSub")]
    public static class Patch_IncidentWorker_Disease_CanFireNowSub
    {
        [HarmonyPostfix]
        public static void CanFireNowSubPostfix(IncidentParms parms, ref bool __result)
        {
            if (!__result)
                return;

            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            Map map = parms.target as Map;
            if (map == null)
                return;

            int difficultyLevel = StorytellerUtility_QingMing.CalculateDifficultyLevel(map);
            
            if (difficultyLevel >= 8)
                return;

            if (Rand.Value > 0.05f)
            {
                __result = false;
            }
        }
    }

    #region 事件苦难点获取补丁

    /// <summary>
    /// 殖民者受伤补丁
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    public static class Patch_Thing_TakeDamage
    {
        [HarmonyPostfix]
        public static void TakeDamagePostfix(Thing __instance, DamageInfo dinfo)
        {
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            if (__instance == null || !(__instance is Pawn pawn))
                return;

            if (!pawn.IsColonist || pawn.Dead)
                return;

            GameComponent_QingMing.AddEventSufferingPoints(
                1, 
                "QING_Suffering_Reason_Injury", 
                pawn, 
                SufferingRecordType.Injury,
                dinfo.Def?.label
            );
        }
    }

    /// <summary>
    /// 殖民者精神崩溃补丁 - 补丁MentalStateHandler.TryStartMentalState方法
    /// </summary>
    // [HarmonyPatch(typeof(MentalStateHandler), "TryStartMentalState")]
    // public static class Patch_MentalStateHandler_TryStartMentalState
    // {
    //     [HarmonyPostfix]
    //     public static void TryStartMentalStatePostfix(MentalStateHandler __instance, ref bool __result, MentalStateDef stateDef)
    //     {
    //         if (!__result)
    //             return;
    // 
    //         if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
    //             return;
    // 
    //         Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
    //         if (pawn == null || !pawn.IsColonist || pawn.Dead)
    //             return;
    // 
    //         if (stateDef != null)
    //         {
    //             GameComponent_QingMing.AddEventSufferingPoints(
    //                 10, 
    //                 "QING_Suffering_Reason_Breakdown", 
    //                 pawn, 
    //                 SufferingRecordType.Breakdown,
    //                 stateDef.label
    //             );
    //         }
    //     }
    // }

    /// <summary>
    /// 殖民者死亡补丁
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "Kill")]
    public static class Patch_Pawn_Kill
    {
        [HarmonyPostfix]
        public static void KillPostfix(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit = null)
        {
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            if (__instance == null || !__instance.IsColonist)
                return;

            GameComponent_QingMing.AddEventSufferingPoints(
                100, 
                "QING_Suffering_Reason_Death", 
                __instance, 
                SufferingRecordType.Death,
                dinfo?.Def?.label ?? exactCulprit?.def?.label
            );

            // 处理失去亲人的殖民者
            NotifyFamilyOfDeath(__instance);
        }

        private static void NotifyFamilyOfDeath(Pawn deadPawn)
        {
            if (deadPawn.relations == null)
                return;

            foreach (var map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn == null || pawn.Dead || pawn == deadPawn)
                        continue;

                    if (pawn.relations != null && pawn.relations.FamilyByBlood.Contains(deadPawn))
                    {
                        GameComponent_QingMing.AddEventSufferingPoints(
                            30, 
                            "QING_Suffering_Reason_FamilyLoss", 
                            pawn, 
                            SufferingRecordType.FamilyLoss,
                            deadPawn.LabelShort
                        );
                    }
                }
            }
        }
    }

    /// <summary>
    /// 殖民者被绑架补丁
    /// </summary>
    // [HarmonyPatch(typeof(Pawn), "TryEscapeOrCarryKidnap")]
    // public static class Patch_Pawn_TryEscapeOrCarryKidnap
    // {
    //     [HarmonyPostfix]
    //     public static void TryEscapeOrCarryKidnapPostfix(Pawn __instance, bool __result)
    //     {
    //         if (!__result)
    //             return;
    // 
    //         if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
    //             return;
    // 
    //         if (__instance == null || !__instance.IsColonist)
    //             return;
    // 
    //         GameComponent_QingMing.AddEventSufferingPoints(
    //             50, 
    //             "QING_Suffering_Reason_Kidnapped", 
    //             __instance, 
    //             SufferingRecordType.Kidnapped
    //         );
    //     }
    // }

    /// <summary>
    /// 殖民者生病补丁 - 补丁HediffSet.AddDirect方法
    /// </summary>
    [HarmonyPatch(typeof(HediffSet), "AddDirect")]
    public static class Patch_HediffSet_AddDirect
    {
        [HarmonyPostfix]
        public static void AddDirectPostfix(HediffSet __instance, Pawn ___pawn, Hediff hediff)
        {
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            if (___pawn == null || !___pawn.IsColonist || ___pawn.Dead)
                return;

            if (hediff == null || hediff.def == null)
                return;

            // 判断是否是疾病
            if (IsDisease(hediff))
            {
                GameComponent_QingMing.AddEventSufferingPoints(
                    15, 
                    "QING_Suffering_Reason_Illness", 
                    ___pawn, 
                    SufferingRecordType.Illness,
                    hediff.def.label
                );
            }
        }

        /// <summary>
        /// 判断是否是疾病
        /// </summary>
        private static bool IsDisease(Hediff hediff)
        {
            if (hediff == null || hediff.def == null)
                return false;

            // 排除伤害类型
            if (hediff.def.injuryProps != null)
                return false;

            // 排除植入物
            if (hediff.def.addedPartProps != null)
                return false;

            // 检查是否是isBad的状态且不是伤害
            if (!hediff.def.isBad)
                return false;

            // 检查hediff的category是否是疾病相关
            if (hediff.def.hediffClass != null && 
                (hediff.def.hediffClass.Name.Contains("Disease") || 
                 hediff.def.hediffClass.Name.Contains("Infection")))
            {
                return true;
            }

            // 检查defName或label中是否包含疾病关键词
            string defName = hediff.def.defName.ToLower();
            string label = hediff.def.label?.ToLower() ?? "";
            
            string[] diseaseKeywords = new string[]
            {
                "flu", "plague", "malaria", "sleepingsickness", "gutworms",
                "muscleparasites", "fibrousmechanites", "sensorymechanites",
                "carcinoma", "woundinfection", "asthma", "dementia",
                "alzheimers", "blindness", "cataract", "hearingloss",
                "badback", "cirrhosis", "abasia", "foodpoisoning",
                "toxicbuildup", "cryptosleepsickness", "resurrectionsickness",
                "malnutrition", "frail", "chemicaldamage", "hangover",
                "disease", "infection", "sickness", "illness", "poison",
                "virus", "bacteria", "parasite", "fever"
            };

            foreach (string keyword in diseaseKeywords)
            {
                if (defName.Contains(keyword) || label.Contains(keyword))
                {
                    return true;
                }
            }

            return false;
        }
    }

    #endregion
}
