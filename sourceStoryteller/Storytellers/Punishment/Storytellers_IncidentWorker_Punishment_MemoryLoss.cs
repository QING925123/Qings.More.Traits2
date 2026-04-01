using RimWorld;
using Verse;
using System.Linq;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 惩罚事件：记忆的流失
    /// 随机一个殖民者随机失去一级热情
    /// </summary>
    public class IncidentWorker_QING_Punishment_MemoryLoss : IncidentWorker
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
            if (!Qing_Mod.Settings.IsEventEnabled("QING_Incident_Punishment_MemoryLoss"))
            {
                return true;
            }

            // 获取有热情的殖民者
            var colonistsWithPassions = map.mapPawns.FreeColonistsSpawned
                .Where(p => p.skills != null && p.skills.skills.Any(s => s.passion > Passion.None))
                .ToList();

            if (colonistsWithPassions.Count == 0)
            {
                SendLetterNoTarget(map);
                return true;
            }

            // 随机选择一个殖民者
            Pawn targetPawn = colonistsWithPassions.RandomElement();

            // 获取该殖民者有热情的技能
            var passionateSkills = targetPawn.skills.skills.Where(s => s.passion > Passion.None).ToList();
            if (passionateSkills.Count == 0)
            {
                SendLetterNoTarget(map);
                return true;
            }

            // 随机选择一个技能
            SkillRecord targetSkill = passionateSkills.RandomElement();

            // 降低热情等级
            Passion oldPassion = targetSkill.passion;
            if (targetSkill.passion == Passion.Major)
            {
                targetSkill.passion = Passion.Minor;
            }
            else if (targetSkill.passion == Passion.Minor)
            {
                targetSkill.passion = Passion.None;
            }

            // 发送信件通知（在修改后发送，确保消息准确）
            SendLetter(targetPawn, targetSkill, oldPassion);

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

        private void SendLetter(Pawn pawn, SkillRecord skill, Passion oldPassion)
        {
            string letterLabel = "QING_Letter_Punishment_MemoryLoss_Label".Translate();
            string passionText = oldPassion switch
            {
                Passion.Major => "QING_Passion_Major".Translate(),
                Passion.Minor => "QING_Passion_Minor".Translate(),
                _ => ""
            };
            string letterText = "QING_Letter_Punishment_MemoryLoss_Text".Translate(pawn.Name.ToStringShort, skill.def.LabelCap, passionText);
            
            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.NegativeEvent,
                new LookTargets(pawn)
            );
        }

        private void SendLetterNoTarget(Map map)
        {
            string letterLabel = "QING_Letter_Punishment_MemoryLoss_Label".Translate();
            string letterText = "QING_Letter_Punishment_MemoryLoss_None_Text".Translate();
            
            Find.LetterStack.ReceiveLetter(
                letterLabel,
                letterText,
                LetterDefOf.NegativeEvent,
                new LookTargets(map.mapPawns.FreeColonistsSpawned.First())
            );
        }
    }
}
