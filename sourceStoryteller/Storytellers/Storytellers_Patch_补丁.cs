using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using QING_Traits;

namespace QING_Storytellers                                                             
{
    [HarmonyPatch(typeof(Game), "FinalizeInit")]
    public static class Patch_Game_FinalizeInit
    {
        [HarmonyPostfix]
        public static void FinalizeInitPostfix()
        {
            if (Current.Game?.storyteller?.def?.defName == "QING_Storyteller_QingMing")
            {
                SufferingEventListenerRegistry.Initialize();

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
            if (__instance == null || !(__instance is Pawn pawn))
                return;

            var context = new SufferingEventContext
            {
                Pawn = pawn,
                DetailedReason = dinfo.Def?.label
            };

            SufferingEventListenerRegistry.TriggerEvent("Injury", context);
        }
    }

    /// <summary>
    /// 殖民者死亡补丁
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "Kill")]
    public static class Patch_Pawn_Kill
    {
        [HarmonyPostfix]
        public static void KillPostfix(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit = null)
        {
            if (__instance == null)
                return;

            // 殖民者死亡
            if (__instance.IsColonist)
            {
                var context = new SufferingEventContext
                {
                    Pawn = __instance,
                    DetailedReason = dinfo?.Def?.label ?? exactCulprit?.def?.label
                };

                SufferingEventListenerRegistry.TriggerEvent("Death", context);

                NotifyFamilyOfDeath(__instance);
            }
            // 养殖动物死亡
            else if (__instance.RaceProps.Animal && __instance.Faction == Faction.OfPlayer)
            {
                var context = new SufferingEventContext
                {
                    Pawn = __instance,
                    DetailedReason = __instance.def?.label
                };

                SufferingEventListenerRegistry.TriggerEvent("AnimalDeath", context);
            }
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
                        var context = new SufferingEventContext
                        {
                            Pawn = pawn,
                            DetailedReason = deadPawn.LabelShort
                        };

                        SufferingEventListenerRegistry.TriggerEvent("FamilyLoss", context);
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
            if (___pawn == null || ___pawn.Dead)
                return;

            if (hediff == null || hediff.def == null)
                return;

            var context = new SufferingEventContext
            {
                Pawn = ___pawn,
                DetailedReason = hediff.def.label,
                AdditionalData = new System.Collections.Generic.Dictionary<string, object>
                {
                    { "hediff", hediff }
                }
            };

            // 判断是否是疾病
            if (IsDisease(hediff))
            {
                if (___pawn.IsColonist)
                {
                    SufferingEventListenerRegistry.TriggerEvent("Illness", context);
                }
                else if (___pawn.RaceProps.Animal && ___pawn.Faction == Faction.OfPlayer)
                {
                    SufferingEventListenerRegistry.TriggerEvent("AnimalSick", context);
                }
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

    /// <summary>
    /// 苦难点事件监听补丁
    /// 使用事件系统监听威胁事件
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_SufferingEventListeners
    {
        private static HashSet<IncidentDef> _specificThreatIncidents;
        private static bool _defsInitialized = false;

        static Patch_SufferingEventListeners()
        {
            Qing_PatchManager.Qing_EventSystem.OnIncidentExecuted += OnIncidentExecuted;
        }

        private static void OnIncidentExecuted(IncidentWorker worker, IncidentParms parms, bool success)
        {
            try
            {
                if (!success)
                {
                    return;
                }

                if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                {
                    return;
                }

                if (worker.def == null)
                {
                    return;
                }

                int currentTick = Find.TickManager.TicksGame;

                if (IsThreatIncident(worker.def))
                {
                    if (worker.def.defName == "RaidEnemy")
                    {
                        var context = new SufferingEventContext
                        {
                            Pawn = null,
                            DetailedReason = worker.def?.label ?? "Raid",
                            AdditionalData = new System.Collections.Generic.Dictionary<string, object>
                            {
                                { "tick", currentTick }
                            }
                        };

                        SufferingEventListenerRegistry.TriggerEvent("Raid", context);
                    }
                    else if (worker.def.defName == "MechCluster")
                    {
                        var context = new SufferingEventContext
                        {
                            Pawn = null,
                            DetailedReason = worker.def?.label ?? "MechCluster",
                            AdditionalData = new System.Collections.Generic.Dictionary<string, object>
                            {
                                { "tick", currentTick }
                            }
                        };

                        SufferingEventListenerRegistry.TriggerEvent("MechCluster", context);
                    }
                    else if (worker.def.defName == "RaidFriendly")
                    {
                        var context = new SufferingEventContext
                        {
                            Pawn = null,
                            DetailedReason = worker.def?.label ?? "Airstrike",
                            AdditionalData = new System.Collections.Generic.Dictionary<string, object>
                            {
                                { "tick", currentTick }
                            }
                        };

                        SufferingEventListenerRegistry.TriggerEvent("Airstrike", context);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 苦难点事件监听补丁错误: {ex}");
            }
        }

        private static bool IsThreatIncident(IncidentDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.category == IncidentCategoryDefOf.ThreatBig || def.category == IncidentCategoryDefOf.ThreatSmall)
            {
                return true;
            }

            return IsSpecificThreatIncident(def);
        }

        private static bool IsSpecificThreatIncident(IncidentDef def)
        {
            if (!_defsInitialized)
            {
                InitializeDefs();
            }

            if (_specificThreatIncidents == null)
            {
                return false;
            }

            return _specificThreatIncidents.Contains(def);
        }

        private static void InitializeDefs()
        {
            _specificThreatIncidents =
            [
                IncidentDefOf.RaidEnemy,
                IncidentDefOf.MechCluster,
                IncidentDefOf.Infestation
            ];

            _defsInitialized = true;
        }
    }

    #endregion
}
