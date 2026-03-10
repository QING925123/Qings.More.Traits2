using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 特性突变剂的使用组件：发起交互任务
    /// </summary>
    public class CompTraitMutationAccess : CompUsable
    {
        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            if (extraTarget.Pawn == null) return;

            AcceptanceReport acceptanceReport = this.CanBeUsedBy(extraTarget.Pawn);
            if (!acceptanceReport.Accepted)
            {
                Messages.Message(acceptanceReport.Reason, MessageTypeDefOf.RejectInput);
                return;
            }

            // 发起自定义 Job，使用与提取剂一致的交互驱动
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitMutate"), this.parent, extraTarget.Pawn);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job);

            Messages.Message("QING_Message_PrepareMutate".Translate(extraTarget.Pawn.LabelShort), MessageTypeDefOf.NeutralEvent);
        }

        public virtual AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike) return "QING_TraitItem_HumanOnly".Translate();
            // 派系限制：只能对不敌对的目标使用
            if (p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer) && !p.IsPrisonerOfColony)
            {
                return "QING_TraitItem_NonHostileOnly".Translate();
            }
            return true;
        }
    }

    /// <summary>
    /// 特性突变剂效果：从预选的三个特性中随机获得一个
    /// </summary>
    public class CompTargetEffect_TraitMutation : CompTargetEffect
    {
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

            var comp = this.parent.TryGetComp<CompMutationTraits>();
            if (comp == null || comp.Traits.Count == 0)
            {
                Messages.Message("QING_Message_MutateFail_NoSequences".Translate(), targetPawn, MessageTypeDefOf.RejectInput);
                return;
            }

            // 从预选的三个中，筛选出目标不冲突且没有的
            var validTraits = comp.Traits.Where(t =>
                !targetPawn.story.traits.HasTrait(t.def) &&
                !targetPawn.story.traits.allTraits.Any(existing => existing.def.ConflictsWith(t.def))
            ).ToList();

            if (validTraits.Count > 0)
            {
                // 随机选择一个
                Trait selectedTraitTemplate = validTraits.RandomElement();
                Trait newTrait = new(selectedTraitTemplate.def, selectedTraitTemplate.Degree);

                targetPawn.story.traits.GainTrait(newTrait);

                // 提升技能等级
                var traitData = newTrait.CurrentData;
                if (traitData != null && traitData.skillGains != null && traitData.skillGains.Count > 0)
                {
                    foreach (var skillGain in traitData.skillGains)
                    {
                        if (targetPawn.skills != null)
                        {
                            SkillRecord skill = targetPawn.skills.GetSkill(skillGain.skill);
                            if (skill != null)
                            {
                                skill.Level += skillGain.amount;
                            }
                        }
                    }
                }

                // 应用强制热情
                if (newTrait.def.forcedPassions != null && newTrait.def.forcedPassions.Count > 0)
                {
                    foreach (var skillDef in newTrait.def.forcedPassions)
                    {
                        if (targetPawn.skills != null)
                        {
                            SkillRecord skill = targetPawn.skills.GetSkill(skillDef);
                            if (skill != null)
                            {
                                // 原版的强制热情是添加一层热情，所以我们也添加一层
                                if (skill.passion < Passion.Major)
                                {
                                    skill.passion = Passion.Major;
                                }
                            }
                        }
                    }
                }

                // 视觉效果
                MoteMaker.MakeAttachedOverlay(targetPawn, DefDatabase<ThingDef>.GetNamed("Mote_ResurrectFlash"), Vector3.zero);

                Messages.Message("QING_Message_MutateSuccess".Translate(targetPawn.LabelShort, newTrait.LabelCap),
                    targetPawn, MessageTypeDefOf.PositiveEvent);

                // 消耗道具
                this.parent.Destroy();
            }
            else
            {
                Messages.Message("QING_Message_MutateFail_Stable".Translate(targetPawn.LabelShort),
                    targetPawn, MessageTypeDefOf.RejectInput);
            }
        }
    }

    /// <summary>
    /// 存储突变剂绑定的三个特性
    /// </summary>
    public class CompMutationTraits : ThingComp
    {
        private List<Trait> traits = [];
        public List<Trait> Traits
        {
            get
            {
                if (traits == null || traits.Count == 0)
                {
                    GenerateRandomTraits();
                }
                return traits;
            }
        }

        private void GenerateRandomTraits()
        {
            traits ??= [];
            if (traits.Count > 0) return;

            // 筛选所有合法特性
            var allAvailable = DefDatabase<TraitDef>.AllDefsListForReading
                .SelectMany(def => def.degreeDatas.Select(d => new { def, data = d }))
                .Where(x =>
                {
                    // 获取当前设置的出现几率
                    float comm = Qing_Mod.Settings.GetCommonality(x.def, x.data);
                    return comm > 0f;
                })
                .ToList();

            if (allAvailable.Count == 0) return;

            // 抽取三个（不重复的 TraitDef）
            for (int i = 0; i < 3; i++)
            {
                if (allAvailable.Count == 0) break;

                var selected = allAvailable.RandomElementByWeight(x => Qing_Mod.Settings.GetCommonality(x.def, x.data));
                traits.Add(new Trait(selected.def, selected.data.degree));

                // 为了多样性，移除已选的 TraitDef 及其所有等级，防止抽到同一个特性的不同等级
                allAvailable.RemoveAll(x => x.def == selected.def);
            }
        }

        public override string TransformLabel(string label)
        {
            if (Traits.Count > 0)
            {
                // 连接所有特性名称，并剥离标签，防止地图乱码
                string traitLabels = string.Join(", ", Traits.Select(t => t.LabelCap.StripTags()));
                return $"{label} ({traitLabels})";
            }
            return label;
        }

        public override string CompInspectStringExtra()
        {
            if (Traits.Count > 0)
            {
                // 在左下角检视栏显示完整列表
                StringBuilder sb = new();
                sb.Append("QING_Inspector_MutateSequences".Translate());
                for (int i = 0; i < Traits.Count; i++)
                {
                    // 此处也剥离标签，保持检视栏整洁
                    sb.Append(Traits[i].LabelCap.StripTags());
                    if (i < Traits.Count - 1) sb.Append(", ");
                }
                return sb.ToString();
            }
            return base.CompInspectStringExtra();
        }

        public override string GetDescriptionPart()
        {
            if (Traits.Count == 0) return null;

            StringBuilder sb = new();
            sb.Append("\n<b>" + "QING_Inspector_MutatePotentialTitle".Translate() + "</b>");

            foreach (var t in Traits)
            {
                // 关键修复：剥离标签并支持自定义颜色，防止嵌套冲突
                string cleanName = t.LabelCap.StripTags();
                string key = $"{t.def.defName}_{t.Degree}";

                Color displayColor = new(0.53f, 1f, 0.53f); // 默认淡绿色
                if (Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                {
                    displayColor = customColor;
                }

                sb.Append("\n\n- ").Append(cleanName.Colorize(displayColor));

                // 1. 基础描述
                string desc = t.def.DataAtDegree(t.Degree).description;
                sb.Append("\n   <i>").Append(LogUtil.FormatDescription(desc)).Append("</i>");

                // 2. 数值加成信息 (仿照 TipString)
                TraitDegreeData data = t.CurrentData;

                // 技能加成
                if (data.skillGains.Count > 0)
                {
                    foreach (var sg in data.skillGains)
                    {
                        sb.Append("\n   · ").Append(sg.skill.LabelCap).Append(": ").Append(sg.amount.ToStringWithSign());
                    }
                }

                // 属性偏移
                if (data.statOffsets != null)
                {
                    foreach (var offset in data.statOffsets)
                    {
                        sb.Append("\n   · ").Append(offset.stat.LabelCap).Append(": ").Append(offset.ValueToStringAsOffset);
                    }
                }

                // 属性系数
                if (data.statFactors != null)
                {
                    foreach (var factor in data.statFactors)
                    {
                        sb.Append("\n   · ").Append(factor.stat.LabelCap).Append(": ").Append(factor.ToStringAsFactor);
                    }
                }

                // 饥饿速率等特殊属性
                if (!Mathf.Approximately(data.hungerRateFactor, 1f))
                {
                    sb.Append("\n   · ").Append("HungerRate".Translate().CapitalizeFirst()).Append(": ").Append(data.hungerRateFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor));
                }
            }

            return sb.ToString();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref traits, "traits", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && traits == null)
            {
                traits = [];
            }
        }
    }

    public class CompProperties_MutationTraits : CompProperties
    {
        public CompProperties_MutationTraits()
        {
            this.compClass = typeof(CompMutationTraits);
        }
    }

    public class CompProperties_TargetEffect_TraitMutation : CompProperties
    {
        public CompProperties_TargetEffect_TraitMutation()
        {
            this.compClass = typeof(CompTargetEffect_TraitMutation);
        }
    }
}