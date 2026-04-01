using RimWorld;
using Verse;
using System.Linq;
using UnityEngine;
using System.Collections.Generic;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 惩罚事件：建筑的叹息
    /// 50%建筑损坏至1耐久
    /// </summary>
    public class IncidentWorker_QING_Punishment_BuildingSigh : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null)
                return false;

            return map.mapPawns.FreeColonistsSpawned.Any();
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null)
                return false;

            // 检查设置中是否启用此事件
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_Punishment_BuildingSigh"))
            {
                return true;
            }

            // 获取所有建筑
            var allBuildings = map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial).ToList();
            
            // 随机选择50%的建筑
            int targetCount = Mathf.CeilToInt(allBuildings.Count * 0.5f);
            var shuffledBuildings = allBuildings.OrderBy(_ => Rand.Value).Take(targetCount).ToList();

            // 损坏选中的建筑至1耐久
            var affectedBuildings = new List<Thing>();
            foreach (Thing building in shuffledBuildings)
            {
                if (building.HitPoints > 1)
                {
                    building.HitPoints = 1;
                    affectedBuildings.Add(building);
                }
            }

            // 发送信件通知，指向所有受影响的建筑
            SendLetter(map, affectedBuildings);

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

        private void SendLetter(Map map, List<Thing> affectedBuildings)
        {
            string letterLabel = "QING_Letter_Punishment_BuildingSigh_Label".Translate();
            string letterText = "QING_Letter_Punishment_BuildingSigh_Text".Translate();
            
            // 指向所有受影响的建筑
            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.NegativeEvent,
                new LookTargets(affectedBuildings)
            );
        }
    }
}
