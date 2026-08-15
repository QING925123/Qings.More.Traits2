using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;
using QING_Traits;

namespace QING_Storytellers
{
    public class IncidentWorker_QingMingReward : IncidentWorker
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
            // 检查设置中是否启用此事件（学习自 VEE：事件开关必须真正生效）
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_QingMingReward"))
            {
                return true;
            }

            Map map = parms.target as Map;
            if (map == null)
                return false;

            int bTraitCount = StorytellerUtility_QingMing.GetBTraitCount(map);

            if (bTraitCount <= 0)
            {
                SendAngryLetter(map);
                return true;
            }

            float rewardValue = StorytellerUtility_QingMing.CalculateRewardValue(map);
            
            var gameComponent = Current.Game.GetComponent<GameComponent_QingMing>();
            int daysUntilNextReward = gameComponent != null ? gameComponent.DaysUntilNextReward : 10;

            Find.WindowStack.Add(new Window_QingMingRewardChoice(map, rewardValue, daysUntilNextReward));

            return true;
        }

        private void SendAngryLetter(Map map)
        {
            string letterText = "QING_Letter_QingMingReward_Angry_Text".Translate();
            Find.LetterStack.ReceiveLetter(
                "QING_Letter_QingMingReward_Angry_Label".Translate(),
                letterText,
                LetterDefOf.NegativeEvent,
                new LookTargets(map.mapPawns.FreeColonistsSpawned.FirstOrDefault())
            );
        }
    }
}
