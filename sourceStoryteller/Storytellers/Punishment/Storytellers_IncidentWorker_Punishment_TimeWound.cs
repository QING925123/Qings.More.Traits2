using RimWorld;
using Verse;
using System.Linq;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 惩罚事件：时间的伤口
    /// 所有殖民者年龄+5岁
    /// </summary>
    public class IncidentWorker_QING_Punishment_TimeWound : IncidentWorker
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
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_Punishment_TimeWound"))
            {
                return true;
            }

            // 首先发送信件通知
            SendLetter(map);

            // 触发风险赌注失败事件（获得诅咒）
            TriggerRiskyGambleFailed();

            // 所有殖民者年龄+5岁
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn.ageTracker != null)
                {
                    // 环世界中1年 = 60天，1天 = 60000ticks，所以5年 = 5 * 60 * 60000 = 18,000,000 ticks
                    long ticksToAdd = 18000000L;
                    pawn.ageTracker.AgeBiologicalTicks += ticksToAdd;
                    pawn.ageTracker.AgeChronologicalTicks += ticksToAdd;
                }
            }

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

        private void SendLetter(Map map)
        {
            string letterLabel = "QING_Letter_Punishment_TimeWound_Label".Translate();
            string letterText = "QING_Letter_Punishment_TimeWound_Text".Translate();
            
            // 指向所有殖民者
            var allColonists = map.mapPawns.FreeColonistsSpawned.ToList();
            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.NegativeEvent,
                new LookTargets(allColonists)
            );
        }
    }
}
