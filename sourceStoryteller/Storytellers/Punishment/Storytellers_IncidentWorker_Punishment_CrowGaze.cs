using RimWorld;
using Verse;
using System.Linq;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 惩罚事件：鸦群的注视
    /// 立刻触发一次袭击，强度为当前强度的1.5倍
    /// </summary>
    public class IncidentWorker_QING_Punishment_CrowGaze : IncidentWorker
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
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_Punishment_CrowGaze"))
            {
                return true;
            }

            // 触发1.5倍强度的袭击
            IncidentParms raidParms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            
            // 计算1.5倍强度
            float originalPoints = raidParms.points;
            raidParms.points = originalPoints * 1.5f;

            // 触发袭击
            bool raidSuccess = IncidentDefOf.RaidEnemy.Worker.TryExecute(raidParms);

            // 发送信件通知
            SendLetter(map);

            // 触发风险赌注失败事件（获得诅咒）
            TriggerRiskyGambleFailed();

            return raidSuccess;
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

        private void SendLetter(Map map)
        {
            string letterLabel = "QING_Letter_Punishment_CrowGaze_Label".Translate();
            string letterText = "QING_Letter_Punishment_CrowGaze_Text".Translate();
            
            // 不指向任何目标
            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.NegativeEvent
            );
        }
    }
}
