using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 超凡特性提取器组件
    /// 继承自普通特性提取器，移除了外交限制
    /// </summary>
    public class CompArchotechTraitsAccess : CompTraitsAccess
    {
        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            Pawn targetPawn = extraTarget.Pawn;
            if (targetPawn == null || targetPawn.story == null) return;

            // 超凡版移除提取限制：可以对任何 Pawn 使用
            if (this.traitDef == null) // 提取模式
            {
                var validTraits = targetPawn.story.traits.allTraits
                    .Where(t => !TraitAvailability.IsInternal(t.def) && !IsGeneTrait(targetPawn, t))
                    .ToList();

                if (validTraits.Count == 0)
                {
                    Messages.Message("QING_TraitItem_NoValidTraits".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }

                Find.WindowStack.Add(new Dialog_TraitSelect(targetPawn, validTraits, this.parent.LabelCapNoCount, "QING_Action_Extract".Translate(), (t) =>
                {
                    this.selectedTraitToExtract = t;
                    this.isExtracting = true;

                    // 启动 Job 进行 3 秒读条（远程）
                    Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitExtract"), this.parent, targetPawn);
                    job.count = 1;
                    pawn.jobs.TryTakeOrderedJob(job);

                    Messages.Message("QING_Message_ArchoLocking".Translate(targetPawn.LabelShort, t.LabelCap), MessageTypeDefOf.NeutralEvent);
                }));
            }
            else // 注入模式
            {
                // 启动 Job 进行 3 秒读条（远程）
                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitInject"), this.parent, targetPawn);
                job.count = 1;
                pawn.jobs.TryTakeOrderedJob(job);

                string traitLabel = this.traitDef.DataAtDegree(this.traitDegree)?.LabelCap ?? this.traitDef.LabelCap;
                Messages.Message("QING_Message_ArchoInjecting".Translate(targetPawn.LabelShort, traitLabel), MessageTypeDefOf.NeutralEvent);
            }
        }

        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike) return "QING_TraitItem_HumanOnly".Translate();

            // 超凡版不进行普通版的外交检查，但保留基本特性检查
            if (this.traitDef == null)
            {
                if (p.story?.traits?.allTraits == null || p.story.traits.allTraits.Count == 0)
                    return "QING_TraitItem_NoTraits".Translate();
            }
            return true;
        }
    }

    /// <summary>
    /// 超凡特性提取器效果组件
    /// 继承自普通特性提取器效果，绕过外交惩罚
    /// </summary>
    public class CompTargetEffect_ArchotechTraitsAccess : CompTargetEffect_TraitsAccess
    {
        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            // 超凡版绕过基类的外交惩罚逻辑，直接执行提取/注入
            var comp = this.CompTraitsAccess;

            if (comp.isExtracting && comp.selectedTraitToExtract != null)
            {
                if (targetPawn.story.traits.allTraits.Contains(comp.selectedTraitToExtract))
                {
                    comp.traitDef = comp.selectedTraitToExtract.def;
                    comp.traitDegree = comp.selectedTraitToExtract.Degree;

                    // 保存技能加成数据并降低技能等级
                    var traitData = comp.selectedTraitToExtract.CurrentData;
                    if (traitData != null && traitData.skillGains != null && traitData.skillGains.Count > 0)
                    {
                        comp.storedSkillGains = [];
                        foreach (var skillGain in traitData.skillGains)
                        {
                            comp.storedSkillGains[skillGain.skill] = skillGain.amount;

                            // 降低对应的技能等级
                            if (targetPawn.skills != null)
                            {
                                SkillRecord skill = targetPawn.skills.GetSkill(skillGain.skill);
                                if (skill != null)
                                {
                                    skill.Level -= skillGain.amount;
                                    if (skill.Level < 0)
                                    {
                                        skill.Level = 0;
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        comp.storedSkillGains = [];
                    }

                    // 保存强制热情数据
                    if (comp.selectedTraitToExtract.def.forcedPassions != null && comp.selectedTraitToExtract.def.forcedPassions.Count > 0)
                    {
                        comp.storedForcedPassions = [.. comp.selectedTraitToExtract.def.forcedPassions];

                        // 移除对应的热情（原版是移除一层热情）
                        if (targetPawn.skills != null)
                        {
                            foreach (var skillDef in comp.selectedTraitToExtract.def.forcedPassions)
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
                    else
                    {
                        comp.storedForcedPassions = [];
                    }

                    targetPawn.story.traits.RemoveTrait(comp.selectedTraitToExtract);
                    comp.selectedTraitToExtract = null;
                    comp.isExtracting = false;

                    string label = comp.traitDef.DataAtDegree(comp.traitDegree)?.LabelCap ?? comp.traitDef.LabelCap;
                    Messages.Message("QING_Message_ExtractSuccess".Translate(user.LabelShort, targetPawn.LabelShort, label), MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    Messages.Message("QING_Message_ExtractFail_NoTrait".Translate(), MessageTypeDefOf.RejectInput);
                    comp.isExtracting = false;
                }
            }
            else if (comp.traitDef != null)
            {
                if (TraitAvailability.IsInternal(comp.traitDef))
                {
                    Messages.Message("QING_TraitItem_NoValidTraits".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }

                Trait newTrait = new(comp.traitDef, comp.traitDegree, false);
                targetPawn.story.traits.GainTrait(newTrait);

                // 恢复技能加成
                if (comp.storedSkillGains != null && comp.storedSkillGains.Count > 0)
                {
                    foreach (var kvp in comp.storedSkillGains)
                    {
                        SkillDef skillDef = kvp.Key;
                        int amount = kvp.Value;

                        if (targetPawn.skills != null)
                        {
                            SkillRecord skill = targetPawn.skills.GetSkill(skillDef);
                            if (skill != null)
                            {
                                skill.Level += amount;
                                if (skill.Level < 0)
                                {
                                    skill.Level = 0;
                                }
                            }
                        }
                    }
                }

                // 恢复强制热情 - 只提升一级热情，而不是直接设置为Major
                if (comp.storedForcedPassions != null && comp.storedForcedPassions.Count > 0)
                {
                    foreach (var skillDef in comp.storedForcedPassions)
                    {
                        if (targetPawn.skills != null)
                        {
                            SkillRecord skill = targetPawn.skills.GetSkill(skillDef);
                            if (skill != null && skill.passion < Passion.Major)
                            {
                                // 只提升一级热情，因为特性本身的forcedPassions已经自动应用了一级
                                skill.passion++;
                            }
                        }
                    }
                }

                string label = newTrait.LabelCap;
                Messages.Message("QING_Message_InjectSuccess".Translate(user.LabelShort, targetPawn.LabelShort, label), MessageTypeDefOf.PositiveEvent);
                this.parent.Destroy();
            }

            if (this.Props.moteDef != null)
                MoteMaker.MakeAttachedOverlay(user, this.Props.moteDef, Vector3.zero);
        }
    }

    /// <summary>
    /// 超凡特性提取器属性类
    /// </summary>
    public class CompProperties_TargetEffectArchotechTraitsAccess : CompProperties_TargetEffectTraitsAccess
    {
        public CompProperties_TargetEffectArchotechTraitsAccess() => this.compClass = typeof(CompTargetEffect_ArchotechTraitsAccess);
    }

    /// <summary>
    /// 目标选择器：仅限人类
    /// </summary>
    public class CompTargetable_HumanlikeOnly : CompTargetable_SinglePawn
    {
        protected override TargetingParameters GetTargetingParameters()
        {
            return new TargetingParameters
            {
                canTargetPawns = true,
                canTargetBuildings = false,
                validator = t => t.HasThing && t.Thing is Pawn p && p.RaceProps.Humanlike
            };
        }
    }
}
