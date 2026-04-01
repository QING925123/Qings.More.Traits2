using RimWorld;
using Verse;
using System.Linq;
using System.Collections.Generic;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 惩罚事件：动物的疯狂
    /// 所有野生动物开始猎杀人类
    /// </summary>
    public class IncidentWorker_QING_Punishment_AnimalMadness : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            if (parms.target is not Map map)
                return false;

            return map.mapPawns.FreeColonistsSpawned.Any();
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (parms.target is not Map map)
                return false;

            // 检查设置中是否启用此事件
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_Punishment_AnimalMadness"))
            {
                return true;
            }

            // 让所有野生动物发狂攻击人类（只针对真正的野生动物，不包括殖民者和商队动物）
            var affectedAnimals = new List<Pawn>();
            foreach (Pawn animal in map.mapPawns.AllPawnsSpawned)
            {
                // 只针对真正的野生动物：必须是动物、未死亡、未倒地、且没有派系
                if (animal.RaceProps.Animal && !animal.Dead && !animal.Downed && animal.Faction == null)
                {
                    // 给动物施加疯狂状态
                    animal.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.ManhunterPermanent);
                    affectedAnimals.Add(animal);
                }
            }

            // 发送信件通知，指向所有受影响的动物
            SendLetter(affectedAnimals);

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

        private void SendLetter(List<Pawn> affectedAnimals)
        {
            string letterLabel = "QING_Letter_Punishment_AnimalMadness_Label".Translate();
            string letterText = "QING_Letter_Punishment_AnimalMadness_Text".Translate();
            
            // 指向所有受影响的动物
            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.NegativeEvent,
                new LookTargets(affectedAnimals)
            );
        }
    }
}
