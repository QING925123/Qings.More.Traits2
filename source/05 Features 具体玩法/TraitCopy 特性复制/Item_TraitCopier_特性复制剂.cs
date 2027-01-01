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
    /// 特性复制剂的主要功能组件
    /// 模仿特性提取剂的实现方式
    /// </summary>
    public class CompTraitCopier : CompUsable
    {
        // 存储复制的特性数据（持久化）
        public TraitDef traitDef;
        public int traitDegree;

        // 存储技能加成数据，用于注入时恢复
        public Dictionary<SkillDef, int> storedSkillGains;

        // 存储强制热情数据，用于注入时恢复
        public List<SkillDef> storedForcedPassions;

        // 仅在单件结算期间由作业绑定，选择随 Job 存档。
        public Trait selectedTraitToCopy;
        public bool isCopying;

        private List<SkillDef> workingKeys = [];
        private List<int> workingValues = [];

        public override string TransformLabel(string label)
        {
            string status = "QING_Status_Empty".Translate();
            if (this.traitDef != null)
            {
                TraitDegreeData data = this.traitDef.DataAtDegree(this.traitDegree);
                string rawLabel = data?.LabelCap ?? this.traitDef.LabelCap;
                string cleanLabel = rawLabel.StripTags();

                // 尝试获取自定义颜色
                string key = $"{this.traitDef.defName}_{this.traitDegree}";
                if (Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                {
                    status = cleanLabel.Colorize(customColor);
                }
                else
                {
                    status = rawLabel; // 保持 XML 原始带颜色的标签
                }
            }
            return $"{label} ({status})";
        }

        public override string GetDescriptionPart()
        {
            if (this.traitDef == null) return null;

            System.Text.StringBuilder sb = new();
            // 1.7 陷阱：Translate() 是 TaggedString，参与 string 拼接会被 op_Implicit 剥标签（<b> 丢失）
            sb.Append("\n<b>" + "QING_Inspector_CopiedTraitLabel".Translate().ToString() + "</b>");

            TraitDegreeData data = this.traitDef.DataAtDegree(this.traitDegree);
            if (data == null) return null;

            // 关键修复：先剥离 data.LabelCap 可能自带的标签，防止与外部 color 标签产生嵌套冲突
            string cleanName = data.LabelCap.StripTags();
            string key = $"{this.traitDef.defName}_{this.traitDegree}";

            Color displayColor = new(0.53f, 1f, 0.53f); // 默认淡绿色 (#88ff88)
            if (Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
            {
                displayColor = customColor;
            }

            sb.Append("\n\n- " + cleanName.Colorize(displayColor));

            // 1. 基础描述
            string desc = data.description ?? this.traitDef.description;
            if (!string.IsNullOrEmpty(desc))
            {
                sb.Append("\n   <i>" + LogUtil.FormatDescription(desc) + "</i>");
            }

            // 2. 数值加成信息
            // 技能加成
            if (data.skillGains != null && data.skillGains.Count > 0)
            {
                foreach (var sg in data.skillGains)
                {
                    sb.Append("\n   · " + sg.skill.LabelCap + ": " + sg.amount.ToStringWithSign());
                }
            }

            // 属性偏移
            if (data.statOffsets != null && data.statOffsets.Count > 0)
            {
                foreach (var offset in data.statOffsets)
                {
                    sb.Append("\n   · " + offset.stat.LabelCap + ": " + offset.ValueToStringAsOffset);
                }
            }

            // 属性系数
            if (data.statFactors != null && data.statFactors.Count > 0)
            {
                foreach (var factor in data.statFactors)
                {
                    sb.Append("\n   · " + factor.stat.LabelCap + ": " + factor.ToStringAsFactor);
                }
            }

            // 饥饿速率等特殊属性
            if (!Mathf.Approximately(data.hungerRateFactor, 1f))
            {
                sb.Append("\n   · " + "HungerRate".Translate().CapitalizeFirst() + ": " + data.hungerRateFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor));
            }

            if (!Mathf.Approximately(data.painFactor, 1f))
            {
                sb.Append("\n   · " + "Pain".Translate().CapitalizeFirst() + ": " + data.painFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor));
            }

            return sb.ToString();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Defs.Look(ref this.traitDef, "traitDef");
            Scribe_Values.Look(ref this.traitDegree, "traitDegree", 0);

            // 序列化技能加成数据
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                this.storedSkillGains ??= [];
            }
            Scribe_Collections.Look(ref this.storedSkillGains, "storedSkillGains", LookMode.Def, LookMode.Value, ref this.workingKeys, ref this.workingValues);

            // 序列化强制热情数据
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                this.storedForcedPassions ??= [];
            }
            Scribe_Collections.Look(ref this.storedForcedPassions, "storedForcedPassions", LookMode.Def);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                this.storedSkillGains ??= [];
                this.storedForcedPassions ??= [];
                if (TraitCopyPolicy.IsUnique(traitDef))
                {
                    traitDef = null;
                    traitDegree = 0;
                    storedSkillGains.Clear();
                    storedForcedPassions.Clear();
                    selectedTraitToCopy = null;
                    isCopying = false;
                }
            }
        }

        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            Pawn targetPawn = extraTarget.Pawn;
            if (targetPawn == null || targetPawn.story == null) return;

            if (this.Props.useJob == null || !this.CanBeUsedBy(pawn, forced))
                return;

            AcceptanceReport acceptanceReport = this.CanBeUsedBy(targetPawn);
            if (!acceptanceReport.Accepted)
            {
                Messages.Message(acceptanceReport.Reason, MessageTypeDefOf.RejectInput);
                return;
            }

            if (this.traitDef == null) // 模式：复制
            {
                // 筛选可复制的特性
                var validTraits = targetPawn.story.traits.allTraits
                    .Where(t => TraitCopyPolicy.CanCopy(t.def) && !IsGeneTrait(targetPawn, t)) // 排除基因特性
                    .ToList();

                if (validTraits.Count == 0)
                {
                    if (targetPawn.story.traits.allTraits.Any(t => TraitCopyPolicy.IsUnique(t.def)))
                        TraitCopyPolicy.Reject();
                    else Messages.Message("QING_TraitItem_NoValidTraits".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }

                Find.WindowStack.Add(new Dialog_TraitSelect(targetPawn, validTraits, this.parent.LabelCapNoCount, "QING_Action_Copy".Translate(), (t) => StartCopyJob(t, targetPawn)));
            }
            else // 模式：注入
            {
                string traitLabel = this.traitDef.DataAtDegree(this.traitDegree)?.LabelCap ?? this.traitDef.LabelCap;
                Messages.Message("QING_TraitItem_PrepareInject".Translate(traitLabel, targetPawn.LabelShort), MessageTypeDefOf.NeutralEvent);
                StartInjectJob(targetPawn);
            }

            void StartCopyJob(Trait trait, Pawn target)
            {
                if (!TraitCopyPolicy.CanCopy(trait?.def))
                {
                    TraitCopyPolicy.Reject();
                    return;
                }

                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitExtract"), this.parent, target);
                JobDriver_TraitInteract.SetSelection(job, trait);
                pawn.jobs.TryTakeOrderedJob(job);
            }

            void StartInjectJob(Pawn target)
            {
                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitInject"), this.parent, target);
                job.count = 1;
                pawn.jobs.TryTakeOrderedJob(job);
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

            if (this.traitDef == null) // 复制检查
            {
                if (p.story?.traits?.allTraits == null || p.story.traits.allTraits.Count == 0)
                    return "QING_TraitItem_NoTraits".Translate();
            }
            else // 注入检查
            {
                if (p.story?.traits == null) return "QING_TraitItem_InvalidTarget".Translate();

                if (p.story.traits.HasTrait(this.traitDef) && p.story.traits.GetTrait(this.traitDef).Degree == this.traitDegree)
                    return "QING_TraitItem_AlreadyHasTrait".Translate();

                if (p.story.traits.HasTrait(this.traitDef))
                    return "QING_TraitItem_ConflictTrait".Translate();

                // 检查冲突特性
                if (this.traitDef.conflictingTraits != null && this.traitDef.conflictingTraits.Count > 0)
                {
                    foreach (var conflictingTraitDef in this.traitDef.conflictingTraits)
                    {
                        if (p.story.traits.HasTrait(conflictingTraitDef))
                        {
                            string newTraitLabel = this.traitDef.DataAtDegree(this.traitDegree)?.LabelCap ?? this.traitDef.LabelCap;
                            // 获取角色身上实际拥有的冲突特性的标签
                            Trait conflictingTrait = p.story.traits.GetTrait(conflictingTraitDef);
                            string conflictingTraitLabel = conflictingTrait?.CurrentData?.LabelCap ?? conflictingTraitDef.LabelCap;
                            return "QING_TraitItem_ConflictWithTrait".Translate(newTraitLabel, conflictingTraitLabel);
                        }
                    }
                }
            }
            return true;
        }

        protected bool IsGeneTrait(Pawn pawn, Trait trait)
        {
            if (pawn.genes == null) return false;
            // 简单检查：如果该特性被任何基因强制赋予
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

        // 两边都必须为空，避免合并时丢失已记录的数据。
        public override bool AllowStackWith(Thing other) =>
            traitDef == null && other.TryGetComp<CompTraitCopier>() is { traitDef: null } && base.AllowStackWith(other);
    }

    public class CompProperties_TargetEffectTraitCopy : CompProperties
    {
        public ThingDef moteDef;
        public CompProperties_TargetEffectTraitCopy() => this.compClass = typeof(CompTargetEffect_TraitCopy);
    }

    public class CompTargetEffect_TraitCopy : CompTargetEffect
    {
        public CompTraitCopier CompTraitCopier => this.parent.GetComp<CompTraitCopier>();
        public CompProperties_TargetEffectTraitCopy Props => (CompProperties_TargetEffectTraitCopy)this.props;

        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            // 读档可能丢失未完成作业的选择。先复核，再产生外交或消耗效果。
            var comp = this.CompTraitCopier;
            if (comp == null) return;
            var pending = comp.isCopying ? comp.selectedTraitToCopy?.def : comp.traitDef;
            if (!TraitCopyPolicy.CanCopy(pending))
            {
                comp.isCopying = false;
                comp.selectedTraitToCopy = null;
                if (TraitCopyPolicy.IsUnique(pending)) TraitCopyPolicy.Reject();
                else Messages.Message("QING_TraitItem_NoValidTraits".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // 外交惩罚：仅限非玩家、非敌对、非囚犯的目标
            if (targetPawn.Faction != null && targetPawn.Faction != Faction.OfPlayer && !targetPawn.Faction.HostileTo(Faction.OfPlayer))
            {
                if (!targetPawn.IsPrisonerOfColony)
                {
                    targetPawn.Faction.TryAffectGoodwillWith(Faction.OfPlayer, -60, true, true, HistoryEventDefOf.UsedHarmfulItem, targetPawn);
                }
            }

            if (comp.isCopying && comp.selectedTraitToCopy != null)
            {
                // 再次验证特性还在
                if (targetPawn.story.traits.allTraits.Contains(comp.selectedTraitToCopy))
                {
                    // 记录数据（复制，不移除）
                    comp.traitDef = comp.selectedTraitToCopy.def;
                    comp.traitDegree = comp.selectedTraitToCopy.Degree;

                    // 保存技能加成数据
                    var traitData = comp.selectedTraitToCopy.CurrentData;
                    if (traitData != null && traitData.skillGains != null && traitData.skillGains.Count > 0)
                    {
                        comp.storedSkillGains = [];
                        foreach (var skillGain in traitData.skillGains)
                        {
                            comp.storedSkillGains[skillGain.skill] = skillGain.amount;
                        }
                    }
                    else
                    {
                        comp.storedSkillGains = [];
                    }

                    // 保存强制热情数据
                    if (comp.selectedTraitToCopy.def.forcedPassions != null && comp.selectedTraitToCopy.def.forcedPassions.Count > 0)
                    {
                        comp.storedForcedPassions = [.. comp.selectedTraitToCopy.def.forcedPassions];
                    }
                    else
                    {
                        comp.storedForcedPassions = [];
                    }

                    // 清理临时状态
                    comp.selectedTraitToCopy = null;
                    comp.isCopying = false;

                    string label = comp.traitDef.DataAtDegree(comp.traitDegree)?.LabelCap ?? comp.traitDef.LabelCap;
                    Messages.Message("QING_Message_CopySuccess".Translate(user.LabelShort, targetPawn.LabelShort, label), MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    Messages.Message("QING_Message_CopyFail_NoTrait".Translate(), MessageTypeDefOf.RejectInput);
                    comp.isCopying = false;
                }
            }
            else if (comp.traitDef != null)
            {
                // 再次检查特性冲突
                if (targetPawn.story.traits.HasTrait(comp.traitDef))
                {
                    Messages.Message("QING_TraitItem_AlreadyHasTrait".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }

                // 检查冲突特性
                if (comp.traitDef.conflictingTraits != null && comp.traitDef.conflictingTraits.Count > 0)
                {
                    foreach (var conflictingTraitDef in comp.traitDef.conflictingTraits)
                    {
                        if (targetPawn.story.traits.HasTrait(conflictingTraitDef))
                        {
                            string newTraitLabel = comp.traitDef.DataAtDegree(comp.traitDegree)?.LabelCap ?? comp.traitDef.LabelCap;
                            Trait conflictingTrait = targetPawn.story.traits.GetTrait(conflictingTraitDef);
                            string conflictingTraitLabel = conflictingTrait?.CurrentData?.LabelCap ?? conflictingTraitDef.LabelCap;
                            Messages.Message("QING_TraitItem_ConflictWithTrait".Translate(newTraitLabel, conflictingTraitLabel), MessageTypeDefOf.RejectInput);
                            return;
                        }
                    }
                }

                // 注入特性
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

                JobDriver_TraitInteract.ConsumeOne(parent);
            }

            if (this.Props.moteDef != null)
                MoteMaker.MakeAttachedOverlay(user, this.Props.moteDef, Vector3.zero);
        }
    }
}