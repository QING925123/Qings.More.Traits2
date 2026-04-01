using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;
using QING_Traits;

namespace QING_Storytellers
{
    /// <summary>
    /// 忘川茗的主要功能组件
    /// </summary>
    public class CompWangchuanTea : CompUsable
    {
        public SkillRecord selectedSkill; // 运行时临时存储选择的技能

        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            Pawn targetPawn = extraTarget.Pawn;
            if (targetPawn == null) return;

            if (this.Props.useJob == null || !this.CanBeUsedBy(pawn, forced))
                return;

            AcceptanceReport acceptanceReport = this.CanBeUsedBy(targetPawn);
            if (!acceptanceReport.Accepted)
            {
                Messages.Message(acceptanceReport.Reason, MessageTypeDefOf.RejectInput);
                return;
            }

            // 过滤出等级大于等于3的技能，因为需要减少3级
            var validSkills = targetPawn.skills.skills
                .Where(s => s.Level >= 3)
                .ToList();

            if (validSkills.Count == 0)
            {
                Messages.Message("QING_WangchuanTea_NoValidSkills".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // 打开技能选择对话框
            Find.WindowStack.Add(new Dialog_SkillSelect(
                targetPawn, 
                validSkills, 
                this.parent.LabelCapNoCount, 
                "QING_Action_Use".Translate(), 
                (s) => StartUseJob(s, targetPawn)
            ));

            void StartUseJob(SkillRecord skill, Pawn target)
            {
                this.selectedSkill = skill;
                // 使用自定义 Job
                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_UseWangchuanTea"), this.parent, target);
                job.count = 1;
                pawn.jobs.TryTakeOrderedJob(job);

                Messages.Message("QING_Message_PrepareUseWangchuanTea".Translate(target.LabelShort, skill.def.label), MessageTypeDefOf.NeutralEvent);
            }
        }

        public virtual AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike) return "QING_TraitItem_HumanOnly".Translate();

            // 派系限制：只能对不敌对的目标使用
            if (p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer) && !p.IsPrisonerOfColony)
            {
                return "QING_TraitItem_NonHostileOnly".Translate();
            }

            if (p.skills?.skills == null || p.skills.skills.Count == 0)
                return "QING_WangchuanTea_NoSkills".Translate();

            // 检查是否有等级大于等于3的技能
            if (!p.skills.skills.Any(s => s.Level >= 3))
                return "QING_WangchuanTea_NoHighLevelSkills".Translate();

            return true;
        }

        public override bool AllowStackWith(Thing other) => false;
    }

    /// <summary>
    /// 忘川茗的目标效果组件
    /// </summary>
    public class CompTargetEffect_WangchuanTea : CompTargetEffect
    {
        public CompProperties_TargetEffectWangchuanTea Props => (CompProperties_TargetEffectWangchuanTea)this.props;

        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            // 外交惩罚
            if (targetPawn.Faction != null && targetPawn.Faction != Faction.OfPlayer && !targetPawn.Faction.HostileTo(Faction.OfPlayer))
            {
                if (!targetPawn.IsPrisonerOfColony)
                {
                    targetPawn.Faction.TryAffectGoodwillWith(Faction.OfPlayer, -20, true, true, HistoryEventDefOf.UsedHarmfulItem, targetPawn);
                }
            }

            var comp = this.parent.GetComp<CompWangchuanTea>();
            if (comp?.selectedSkill != null)
            {
                SkillRecord skill = comp.selectedSkill;
                string skillName = skill.def.label;

                // 减少技能等级
                skill.Level -= 3;
                // 确保技能等级不小于0
                if (skill.Level < 0)
                {
                    skill.Level = 0;
                }

                // 增加热情
                if (skill.passion < Passion.Major)
                {
                    skill.passion++;
                }

                Messages.Message("QING_Message_UseWangchuanTeaSuccess".Translate(
                    user.LabelShort, 
                    targetPawn.LabelShort, 
                    skillName, 
                    skill.Level.ToString(),
                    skill.passion.GetLabel().Translate()
                ), MessageTypeDefOf.PositiveEvent);
                this.parent.Destroy();
            }

            if (this.Props.moteDef != null)
                MoteMaker.MakeAttachedOverlay(user, this.Props.moteDef, Vector3.zero);
        }
    }

    /// <summary>
    /// 忘川茗的组件属性定义
    /// </summary>
    public class CompProperties_TargetEffectWangchuanTea : CompProperties
    {
        public ThingDef moteDef;
        public CompProperties_TargetEffectWangchuanTea() => this.compClass = typeof(CompTargetEffect_WangchuanTea);
    }
}