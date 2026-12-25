using RimWorld;
using System;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 特性移除剂的主要功能组件
    /// </summary>
    public class CompTraitRemover : CompUsable
    {
        public Trait selectedTrait; // 运行时临时存储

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

            // 过滤基因特性
            var validTraits = targetPawn.story.traits.allTraits
                .Where(t => !IsGeneTrait(targetPawn, t))
                .ToList();

            if (validTraits.Count == 0)
            {
                Messages.Message("QING_TraitItem_NoValidTraits".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            Find.WindowStack.Add(new Dialog_TraitSelect(targetPawn, validTraits, this.parent.LabelCapNoCount, "QING_Action_Remove".Translate(), (t) => StartRemoveJob(t, targetPawn)));

            void StartRemoveJob(Trait trait, Pawn target)
            {
                this.selectedTrait = trait;
                // 使用自定义 Job
                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitRemove"), this.parent, target);
                job.count = 1;
                pawn.jobs.TryTakeOrderedJob(job);

                Messages.Message("QING_Message_PrepareRemove".Translate(target.LabelShort, trait.LabelCap), MessageTypeDefOf.NeutralEvent);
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

            if (p.story?.traits?.allTraits == null || p.story.traits.allTraits.Count == 0)
                return "QING_TraitItem_NoTraits".Translate();

            return true;
        }

        private bool IsGeneTrait(Pawn pawn, Trait trait)
        {
            if (pawn.genes == null) return false;
            foreach (var gene in pawn.genes.GenesListForReading)
            {
                if (gene.Active && gene.def.forcedTraits != null)
                {
                    foreach (var gt in gene.def.forcedTraits)
                    {
                        if (gt.def == trait.def && gt.degree == trait.Degree) return true;
                    }
                }
            }
            return false;
        }

        public override bool AllowStackWith(Thing other) => false;
    }

    public class CompTargetEffect_TraitRemoval : CompTargetEffect
    {
        public CompProperties_TargetEffectTraitRemoval Props => (CompProperties_TargetEffectTraitRemoval)this.props;

        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            // 外交惩罚
            if (targetPawn.Faction != null && targetPawn.Faction != Faction.OfPlayer && !targetPawn.Faction.HostileTo(Faction.OfPlayer))
            {
                if (!targetPawn.IsPrisonerOfColony)
                {
                    targetPawn.Faction.TryAffectGoodwillWith(Faction.OfPlayer, -60, true, true, HistoryEventDefOf.UsedHarmfulItem, targetPawn);
                }
            }

            var comp = this.parent.GetComp<CompTraitRemover>();
            if (comp?.selectedTrait != null)
            {
                // 再次检查特性是否还存在
                if (targetPawn.story.traits.allTraits.Contains(comp.selectedTrait))
                {
                    string label = comp.selectedTrait.LabelCap;

                    // 降低由特性添加的技能等级
                    var traitData = comp.selectedTrait.CurrentData;
                    if (traitData != null && traitData.skillGains != null && traitData.skillGains.Count > 0)
                    {
                        foreach (var skillGain in traitData.skillGains)
                        {
                            if (targetPawn.skills != null)
                            {
                                SkillRecord skill = targetPawn.skills.GetSkill(skillGain.skill);
                                if (skill != null)
                                {
                                    skill.Level -= skillGain.amount;
                                    // 确保技能等级不小于0
                                    if (skill.Level < 0)
                                    {
                                        skill.Level = 0;
                                    }
                                }
                            }
                        }
                    }

                    // 移除由特性添加的强制热情
                    if (comp.selectedTrait.def.forcedPassions != null && comp.selectedTrait.def.forcedPassions.Count > 0)
                    {
                        foreach (var skillDef in comp.selectedTrait.def.forcedPassions)
                        {
                            if (targetPawn.skills != null)
                            {
                                SkillRecord skill = targetPawn.skills.GetSkill(skillDef);
                                if (skill != null)
                                {
                                    // 只移除一层热情，而不是直接设置为None
                                    if (skill.passion > Passion.None)
                                    {
                                        skill.passion--;
                                    }
                                }
                            }
                        }
                    }

                    // 使用官方 API 安全移除
                    targetPawn.story.traits.RemoveTrait(comp.selectedTrait);

                    Messages.Message("QING_Message_RemoveSuccess".Translate(user.LabelShort, targetPawn.LabelShort, label), MessageTypeDefOf.PositiveEvent);
                    this.parent.Destroy();
                }
                else
                {
                    Messages.Message("QING_Message_RemoveFail_NoTrait".Translate(), MessageTypeDefOf.RejectInput);
                }
            }

            if (this.Props.moteDef != null)
                MoteMaker.MakeAttachedOverlay(user, this.Props.moteDef, Vector3.zero);
        }
    }

    public class CompProperties_TargetEffectTraitRemoval : CompProperties
    {
        public ThingDef moteDef;
        public CompProperties_TargetEffectTraitRemoval() => this.compClass = typeof(CompTargetEffect_TraitRemoval);
    }
}