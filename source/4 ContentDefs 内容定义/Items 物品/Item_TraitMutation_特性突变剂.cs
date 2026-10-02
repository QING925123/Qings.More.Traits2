using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;
using UnityEngine;
using HarmonyLib;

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
                // 使用联机兼容的确定性随机选择，确保联机同步
                Trait selectedTraitTemplate = MPSafeRandom.SelectFromList(validTraits, targetPawn, "Mutator_Trait");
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

                // 应用强制热情 - 只提升一级热情，而不是直接设置为Major
                if (newTrait.def.forcedPassions != null && newTrait.def.forcedPassions.Count > 0)
                {
                    foreach (var skillDef in newTrait.def.forcedPassions)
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

                // 使用联机兼容的确定性权重随机选择，确保联机同步
                var selected = MPSafeRandom.SelectFromListByWeight(allAvailable,
                    x => Qing_Mod.Settings.GetCommonality(x.def, x.data), null, "Mutator_Draw3");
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
                // 空引用保护：过滤null的Trait和LabelCap，再进行连接
                string traitLabels = string.Join(", ", Traits.Where(t => t != null && t.LabelCap != null).Select(t => t.LabelCap.StripTags()));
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
                    // 空引用保护：检查Trait对象和LabelCap是否为null
                    if (Traits[i] != null && Traits[i].LabelCap != null)
                    {
                        // 此处也剥离标签，保持检视栏整洁
                        sb.Append(Traits[i].LabelCap.StripTags());
                    }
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
                // 空引用保护：跳过无效的Trait对象
                if (t == null || t.def == null) continue;

                // 关键修复：剥离标签并支持自定义颜色，防止嵌套冲突
                string cleanName = t.LabelCap?.StripTags() ?? t.def.label ?? "Unknown";
                string key = $"{t.def.defName}_{t.Degree}";

                Color displayColor = new(0.53f, 1f, 0.53f); // 默认淡绿色
                if (Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                {
                    displayColor = customColor;
                }

                sb.Append("\n\n- " + cleanName.Colorize(displayColor));

                // 1. 基础描述
                TraitDegreeData degreeData = t.def.DataAtDegree(t.Degree);
                if (degreeData != null)
                {
                    string desc = degreeData.description;
                    if (!string.IsNullOrEmpty(desc))
                    {
                        sb.Append("\n   <i>" + LogUtil.FormatDescription(desc) + "</i>");
                    }

                    // 2. 数值加成信息 (仿照 TipString)
                    TraitDegreeData data = t.CurrentData;

                    // 空引用保护：检查CurrentData是否为null
                    if (data != null)
                    {
                        // 技能加成
                        if (data.skillGains != null && data.skillGains.Count > 0)
                        {
                            foreach (var sg in data.skillGains)
                            {
                                if (sg != null && sg.skill != null)
                                {
                                    sb.Append("\n   · " + sg.skill.LabelCap + ": " + sg.amount.ToStringWithSign());
                                }
                            }
                        }

                        // 属性偏移
                        if (data.statOffsets != null)
                        {
                            foreach (var offset in data.statOffsets)
                            {
                                if (offset != null && offset.stat != null)
                                {
                                    sb.Append("\n   · " + offset.stat.LabelCap + ": " + offset.ValueToStringAsOffset);
                                }
                            }
                        }

                        // 属性系数
                        if (data.statFactors != null)
                        {
                            foreach (var factor in data.statFactors)
                            {
                                if (factor != null && factor.stat != null)
                                {
                                    sb.Append("\n   · " + factor.stat.LabelCap + ": " + factor.ToStringAsFactor);
                                }
                            }
                        }

                        // 饥饿速率等特殊属性
                        if (!Mathf.Approximately(data.hungerRateFactor, 1f))
                        {
                            sb.Append("\n   · " + "HungerRate".Translate().CapitalizeFirst() + ": " + data.hungerRateFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor));
                        }
                    }
                }
            }

            return sb.ToString();
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (traits == null || traits.Count == 0)
            {
                GenerateRandomTraits();
            }
        }

        public override void PostPostMake()
        {
            base.PostPostMake();
            GenerateRandomTraits();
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

    /// <summary>
    /// 特性突变剂堆叠阻止补丁
    /// 通过 Harmony 修补 Thing.CanStackWith 方法，确保不同特性的突变剂不会堆叠在一起
    /// </summary>
    [StaticConstructorOnStartup]
    public static class TraitMutationAgent_StackingPatch
    {
        static TraitMutationAgent_StackingPatch()
        {
            try
            {
                var harmony = new Harmony("QING_Traits.MutationAgentStacking");
                
                // 修补 Thing.CanStackWith 方法
                var originalMethod = typeof(Thing).GetMethod("CanStackWith", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (originalMethod != null)
                {
                    var prefixMethod = typeof(TraitMutationAgent_StackingPatch).GetMethod("CanStackWith_Prefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                    harmony.Patch(originalMethod, prefix: new HarmonyMethod(prefixMethod));
                    LogUtil.Message("[QING_Traits] TraitMutationAgent stacking patch applied successfully.");
                }
                else
                {
                    LogUtil.Warning("[QING_Traits] Could not find Thing.CanStackWith method to patch.");
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"[QING_Traits] Failed to apply TraitMutationAgent stacking patch: {ex.Message}");
            }
        }

        /// <summary>
        /// 前缀补丁：在 CanStackWith 执行前检查是否为特性突变剂
        /// 如果两个物品都是特性突变剂且特性组合不同，则阻止堆叠
        /// </summary>
        public static bool CanStackWith_Prefix(Thing __instance, Thing other, ref bool __result)
        {
            // 检查是否为特性突变剂
            if (__instance.def.defName != "QING_TraitMutationAgent" || other.def.defName != "QING_TraitMutationAgent")
            {
                // 不是特性突变剂，让原方法继续执行
                return true;
            }

            // 获取两个物品的特性组件
            var comp1 = __instance.TryGetComp<CompMutationTraits>();
            var comp2 = other.TryGetComp<CompMutationTraits>();

            // 如果任一组件为空，让原方法处理
            if (comp1 == null || comp2 == null)
            {
                return true;
            }

            // 比较特性组合是否相同
            var traits1 = comp1.Traits;
            var traits2 = comp2.Traits;

            // 如果特性数量不同，肯定不能堆叠
            if (traits1.Count != traits2.Count)
            {
                __result = false;
                return false; // 跳过原方法
            }

            // 比较每个特性是否相同
            for (int i = 0; i < traits1.Count; i++)
            {
                var t1 = traits1[i];
                var t2 = traits2[i];

                // 如果特性定义或等级不同，则不能堆叠
                if (t1.def != t2.def || t1.Degree != t2.Degree)
                {
                    __result = false;
                    return false; // 跳过原方法
                }
            }

            // 特性组合完全相同，可以堆叠（让原方法继续执行）
            return true;
        }
    }
}