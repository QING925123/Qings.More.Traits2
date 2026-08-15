using RimWorld;
using System.Collections.Generic;
using Verse;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 鸦语引路人-青茗 难度升级袭击
    /// 难度升级时触发的袭击
    /// </summary>
    public class IncidentWorker_QingMingDifficultyRaid : IncidentWorker
    {
        protected override bool CanFireNowSub(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null)
                return false;

            if (!map.mapPawns.FreeColonistsSpawned.Any())
                return false;

            // 检查当前难度等级
            int difficultyLevel = StorytellerUtility_QingMing.CalculateDifficultyLevel(map);
            if (difficultyLevel <= 0)
                return false;

            return true;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            // 检查设置中是否启用此事件（学习自 VEE：事件开关必须真正生效）
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_QingMingDifficultyRaid"))
            {
                return true;
            }

            Map map = parms.target as Map;
            if (map == null)
                return false;
            if (!map.mapPawns.FreeColonistsSpawned.Any())
                return false;
            // 获取当前难度等级
            int difficultyLevel = StorytellerUtility_QingMing.CalculateDifficultyLevel(map);
            // 计算袭击点数（与升级后的强度一致）
            float threatPoints = parms.points * StorytellerUtility_QingMing.GetThreatPointsFactor(difficultyLevel, map);
            parms.points = threatPoints;
            // 使用原版袭击事件
            IncidentDef raidDef = DefDatabase<IncidentDef>.GetNamedSilentFail("RaidEnemy");
            if (raidDef == null)
                return false;
            // 执行袭击
            if (!raidDef.Worker.TryExecute(parms))
            {
                return false;
            }
            // 根据难度等级选择对应的信件文本
            string letterTextKey = GetLetterTextKey(difficultyLevel);
            string letterText = letterTextKey.Translate(new NamedArgument[] {
                new NamedArgument("level", difficultyLevel.ToString()),
                new NamedArgument("intensity", (threatPoints * 100f).ToString("F0"))
            });
            Find.LetterStack.ReceiveLetter(
                "QING_Letter_QingMingDifficultyRaid_Label".Translate(),
                letterText,
                LetterDefOf.ThreatBig,
                new LookTargets(parms.spawnCenter, map)
            );
            return true;
        }

        /// <summary>
        /// 根据难度等级获取对应的信件文本key
        /// </summary>
        private string GetLetterTextKey(int difficultyLevel)
        {
            switch (difficultyLevel)
            {
                case 1:
                    return "QING_Letter_QingMingDifficultyRaid_1_Text";
                case 2:
                    return "QING_Letter_QingMingDifficultyRaid_2_Text";
                case 3:
                    return "QING_Letter_QingMingDifficultyRaid_3_Text";
                case 4:
                    return "QING_Letter_QingMingDifficultyRaid_4_Text";
                case 5:
                    return "QING_Letter_QingMingDifficultyRaid_5_Text";
                case 6:
                    return "QING_Letter_QingMingDifficultyRaid_6_Text";
                case 7:
                    return "QING_Letter_QingMingDifficultyRaid_7_Text";
                case 8:
                    return "QING_Letter_QingMingDifficultyRaid_8_Text";
                default:
                    return "QING_Letter_QingMingDifficultyRaid_1_Text";
            }
        }
    }
}
