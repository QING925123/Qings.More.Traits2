using RimWorld;
using Verse;
using System.Linq;
using System.Collections.Generic;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 惩罚事件：收成的背叛
    /// 所有农作物瞬间枯萎
    /// </summary>
    public class IncidentWorker_QING_Punishment_HarvestBetrayal : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null)
                return false;

            // 检查是否有可收获的植物
            return HasHarvestablePlants(map);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null)
                return false;

            // 检查设置中是否启用此事件
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_Punishment_HarvestBetrayal"))
            {
                return true;
            }

            // 检查是否有可收获的植物，如果没有就跳过
            if (!HasHarvestablePlants(map))
            {
                return false;
            }

            // 首先收集所有可收获的植物（只针对生活区或种植区）
            var plantsToBlight = new List<Plant>();
            foreach (Thing thing in map.listerThings.AllThings)
            {
                if (thing is Plant plant)
                {
                    // 检查植物是否在生活区或种植区
                    bool inHomeArea = map.areaManager.Home[plant.Position];
                    bool inGrowingZone = map.zoneManager.ZoneAt(plant.Position) is Zone_Growing;
                    
                    if ((plant.HarvestableNow || plant.def.plant.Harvestable) && (inHomeArea || inGrowingZone))
                    {
                        plantsToBlight.Add(plant);
                    }
                }
            }

            // 让所有农作物感染枯萎病
            foreach (Plant plant in plantsToBlight)
            {
                plant.CropBlighted();
            }

            // 发送信件通知，指向所有受影响的植物
            SendLetter(map, plantsToBlight);

            // 触发风险赌注失败事件（获得诅咒）
            TriggerRiskyGambleFailed();

            return true;
        }

        private void TriggerRiskyGambleFailed()
        {
            var context = new SufferingEventContext
            {
                Pawn = null,
                DetailedReason = "RiskyGamble"
            };

            SufferingEventListenerRegistry.TriggerEvent("RiskyGamble", context);
        }

        /// <summary>
        /// 检查地图上是否有可收获的植物
        /// </summary>
        private bool HasHarvestablePlants(Map map)
        {
            foreach (Thing thing in map.listerThings.AllThings)
            {
                if (thing is Plant plant)
                {
                    if (plant.HarvestableNow || plant.def.plant.Harvestable)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void SendLetter(Map map, List<Plant> affectedPlants)
        {
            string letterLabel = "QING_Letter_Punishment_HarvestBetrayal_Label".Translate();
            string letterText = "QING_Letter_Punishment_HarvestBetrayal_Text".Translate();
            
            // 指向所有受影响的植物
            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.NegativeEvent,
                new LookTargets(affectedPlants)
            );
        }
    }
}
