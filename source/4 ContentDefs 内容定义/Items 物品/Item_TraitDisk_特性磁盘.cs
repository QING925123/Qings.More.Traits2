using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 特性磁盘数据容器组件
    /// 负责存储随机生成的特性、动态定价、显示逻辑
    ///
    /// 设计参考：Polarisbloc.CompTraitreleaser
    /// 改进点：
    /// 1. 仅支持单向获取（无提取功能）
    /// 2. 特性池限制为QING_等级特性（commonality > 0）
    /// 3. 动态市场价值根据稀有度浮动
    /// </summary>
    public class CompTraitDisk : ThingComp
    {
        private Trait storedTrait;

        #region 核心生命周期方法

        public override void PostPostMake()
        {
            base.PostPostMake();
            GenerateRandomTrait();
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (storedTrait == null && !respawningAfterLoad)
            {
                GenerateRandomTrait();
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Deep.Look(ref storedTrait, "storedTrait");
        }

        #endregion



        #region 特性生成算法

        private void GenerateRandomTrait()
        {
            try
            {
                // ===== 优先走特性池 =====
                // 「必须在稀有度系统里」由 QING_Pool_RarityDeclared 的 RarityDeclared 筛选器负责，
                // commonality > 0 由池抽取天然保证，这里只负责抽 1 个。
                string poolKey = (props as CompProperties_TraitDisk)?.traitPool;
                if (!poolKey.NullOrEmpty())
                {
                    List<Trait> fromPool = TraitPool.TraitPoolQuery.DrawTraits(poolKey, 1, "TraitDisk");
                    if (fromPool.Count > 0)
                    {
                        storedTrait = fromPool[0];
                        return;
                    }

                    LogUtil.Warning($"[QING_Traits] 特性磁盘生成失败：池 {poolKey} 中没有符合条件的特性候选（池可能被筛空或在设置里被关闭）");
                    return;
                }

                // ===== 未配置池：沿用原有的全库抽取逻辑 =====
                var candidates = CollectValidTraitCandidates();

                if (candidates.Count == 0)
                {
                    LogUtil.Warning("[QING_Traits] 特性磁盘生成失败：没有找到符合条件的特性候选");
                    return;
                }

                // 使用联机兼容的确定性权重随机选择，确保联机同步
                var (def, data) = MPSafeRandom.SelectFromListByWeight(candidates,
                    x => Qing_Mod.Settings.GetCommonality(x.def, x.data), null, "TraitDisk");

                storedTrait = new Trait(def, data.degree);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 特性磁盘生成异常: {ex.Message}");
            }
        }

        private List<(TraitDef def, TraitDegreeData data)> CollectValidTraitCandidates()
        {
            var result = new List<(TraitDef def, TraitDegreeData data)>();

            foreach (var traitDef in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                if (!IsInRaritySystem(traitDef)) continue;

                foreach (var degreeData in traitDef.degreeDatas)
                {
                    float comm = Qing_Mod.Settings.GetCommonality(traitDef, degreeData);
                    if (comm > 0f)
                    {
                        result.Add((traitDef, degreeData));
                    }
                }
            }

            return result;
        }

        private bool IsInRaritySystem(TraitDef traitDef)
        {
            if (traitDef.HasModExtension<TraitRaritySystem.TraitRarityExtension>())
                return true;

            var rarityLists = DefDatabase<TraitRaritySystem.TraitRarityListDef>.AllDefs;
            foreach (var list in rarityLists)
            {
                if (list.traitDefNames.Any(name =>
                {
                    string[] parts = name.Split(':');
                    return parts[0] == traitDef.defName;
                }))
                {
                    return true;
                }
            }

            return false;
        }



        #endregion

        #region 显示与交互重写

        public override string TransformLabel(string label)
        {
            if (storedTrait == null) return label;

            // 直接使用trait.LabelCap，因为它已经包含了颜色标签（由TraitColorLoader处理）
            string traitName = storedTrait.LabelCap;

            return $"{label} ({traitName})";
        }

        public override string CompInspectStringExtra()
        {
            if (storedTrait == null) return null;

            StringBuilder sb = new();

            // 直接使用storedTrait.LabelCap，因为它已经包含了颜色标签（由TraitColorLoader处理）
            string traitName = storedTrait.LabelCap;
            
            var ext = storedTrait.def.GetModExtension<TraitRaritySystem.TraitRarityExtension>();
            
            if (ext != null)
            {
                sb.Append("QING_TraitDisk_InspectInfo".Translate(traitName));
                
                // 显示稀有度标签
                var rarityDef = ext.GetRarityDef();
                if (rarityDef != null)
                {
                    // 稀有度标签使用Colorize方法添加颜色
                    sb.Append("\n  ").Append("QING_TraitDisk_RarityLabel".Translate(rarityDef.label.Colorize(rarityDef.GetColor())));
                }
            }
            else
            {
                sb.Append("QING_TraitDisk_InspectInfo".Translate(traitName));
            }

            return sb.ToString().TrimEnd();
        }

        public override bool AllowStackWith(Thing other)
        {
            if (!base.AllowStackWith(other))
            {
                return false;
            }
            CompTraitDisk otherComp = other.TryGetComp<CompTraitDisk>();
            if (otherComp != null && storedTrait != null && otherComp.StoredTrait != null)
            {
                // 只有当两个磁盘存储的特性相同时才允许堆叠
                return storedTrait.def == otherComp.StoredTrait.def && storedTrait.Degree == otherComp.StoredTrait.Degree;
            }
            return false;
        }

        public override string GetDescriptionPart()
        {
            if (storedTrait == null) return null;

            StringBuilder sb = new();

            sb.AppendLine();
            sb.AppendLine("<b>" + "QING_TraitDisk_BuiltInTraitTitle".Translate() + "</b>");

            // 直接使用storedTrait.LabelCap，因为它已经包含了颜色标签（由TraitColorLoader处理）
            string traitName = storedTrait.LabelCap;
            
            // 显示带颜色的特性名称
            sb.AppendLine("- " + traitName);

            // 特性描述
            string desc = storedTrait.CurrentData.description;
            if (!string.IsNullOrEmpty(desc))
            {
                sb.AppendLine("  <i>" + LogUtil.FormatDescription(desc) + "</i>");
            }

            // 技能加成
            var data = storedTrait.CurrentData;
            if (data.skillGains != null && data.skillGains.Count > 0)
            {
                sb.AppendLine("  <b>" + "QING_TraitDisk_SkillGains".Translate() + "</b>");
                foreach (var sg in data.skillGains)
                {
                    sb.AppendLine("  · " + sg.skill.LabelCap + ": " + sg.amount.ToStringWithSign());
                }
            }

            // 属性偏移
            if (data.statOffsets != null)
            {
                foreach (var offset in data.statOffsets)
                {
                    sb.AppendLine("  · " + offset.stat.LabelCap + ": " + offset.ValueToStringAsOffset);
                }
            }

            // 属性系数
            if (data.statFactors != null)
            {
                foreach (var factor in data.statFactors)
                {
                    sb.AppendLine("  · " + factor.stat.LabelCap + ": " + factor.ToStringAsFactor);
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// 获取干净的特性名称（剥离RichText标签）
        /// 参考羁绊组件HediffComp_羁绊.cs的GetTraitLabel实现
        /// 参考提取剂Item_特性提取剂.cs的cleanLabel处理方式
        /// </summary>
        private string GetCleanTraitLabel(Trait trait)
        {
            if (trait == null) return "";

            // 尝试获取当前degree的标签
            string label = trait.LabelCap;
            if (!string.IsNullOrEmpty(label))
            {
                return label.StripTags(); // 剥离可能存在的颜色标签
            }

            // 如果当前标签为空，尝试获取第一个degree的标签
            if (trait.def.degreeDatas != null && trait.def.degreeDatas.Count > 0)
            {
                string firstLabel = trait.def.degreeDatas[0].LabelCap;
                if (!string.IsNullOrEmpty(firstLabel))
                {
                    return firstLabel.StripTags();
                }
            }

            // 如果都为空，使用defName
            if (trait.def != null)
            {
                return trait.def.defName;
            }

            return "";
        }

        private string GetConflictingTraitsInfo(Trait trait)
        {
            List<string> conflictNames = [];

            if (trait.def.degreeDatas.Count > 1)
            {
                foreach (var dd in trait.def.degreeDatas)
                {
                    if (dd.degree != trait.Degree)
                    {
                        conflictNames.Add(new Trait(trait.def, dd.degree).LabelCap.StripTags());
                    }
                }
            }

            foreach (var otherDef in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                if (otherDef == trait.def) continue;
                if (trait.def.ConflictsWith(otherDef) || otherDef.ConflictsWith(trait.def))
                {
                    conflictNames.Add(otherDef.LabelCap);
                }
            }

            if (conflictNames.Count > 0)
            {
                return "QING_TraitDisk_ConflictWarning".Translate(string.Join(", ", conflictNames));
            }

            return null;
        }

        #endregion

        #region 公共访问接口

        public Trait StoredTrait => storedTrait;

        #endregion
    }

    public class CompProperties_TraitDisk : CompProperties
    {
        /// <summary>
        /// 出货来源的池 key（对应 QING_PoolDef 的 defName，或标签池 key「QING_Pool_Tag:标签名」）。
        ///
        /// 【留空 = 保持旧行为】
        /// 不填时仍走「全库 × 每档 degree、必须在稀有度系统里、commonality &gt; 0」的老逻辑。
        /// 填了则完全交给特性池系统，本类不再做任何 Def 级筛选。
        /// </summary>
        public string traitPool;

        public CompProperties_TraitDisk()
        {
            compClass = typeof(CompTraitDisk);
        }
    }

    /// <summary>
    /// 特性磁盘使用组件 - 继承自CompUsable，负责处理目标选择和使用触发
    /// 参考突变剂CompTraitMutationAccess的实现模式
    /// </summary>
    public class CompUsable_TraitDisk : CompUsable
    {
        /// <summary>
        /// 发起使用任务 - 可以对自己或对其他人类目标使用
        /// </summary>
        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            // 支持对extraTarget指定的目标使用（可以是其他人），如果未指定则对自己使用
            if (extraTarget.Pawn == null) return;

            Pawn targetPawn = extraTarget.Pawn;

            // 前置检查：目标必须是有效的人类角色
            AcceptanceReport acceptanceReport = CanBeUsedBy(targetPawn);
            if (!acceptanceReport.Accepted)
            {
                Messages.Message(acceptanceReport.Reason, MessageTypeDefOf.RejectInput);
                return;
            }

            // 获取数据组件验证特性存在
            var diskComp = this.parent.TryGetComp<CompTraitDisk>();
            if (diskComp == null || diskComp.StoredTrait == null)
            {
                Messages.Message("QING_TraitDisk_Error_NoTrait".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // 使用自定义Job进行交互，确保CompTargetEffect_TraitDisk.DoEffectOn被调用
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitMutate"), this.parent, targetPawn);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job);

            Messages.Message("QING_TraitDisk_PrepareMessage".Translate(targetPawn.LabelShort), MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>
        /// 检查目标是否可以使用该道具
        /// </summary>
        public virtual AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike)
                return "QING_TraitItem_HumanOnly".Translate();

            return true;
        }
    }

    /// <summary>
    /// 特性磁盘效果组件 - 继承自CompTargetEffect，负责实际的效果执行
    /// 参数user是使用者，target是被选中的目标Pawn
    /// 参考突变剂CompTargetEffect_TraitMutation的实现模式
    /// </summary>
    public class CompTargetEffect_TraitDisk : CompTargetEffect
    {
        /// <summary>
        /// 执行效果核心逻辑
        /// 参数user是使用者，target是被选中的目标Thing（应该是Pawn）
        /// 流程：检查 → 给予特性 → 技能同步 → 视觉特效 → 销毁道具
        /// </summary>
        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            if (!targetPawn.RaceProps.Humanlike)
            {
                Messages.Message("QING_TraitItem_HumanOnly".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // 获取数据组件
            var diskComp = parent.TryGetComp<CompTraitDisk>();
            if (diskComp == null || diskComp.StoredTrait == null)
            {
                Messages.Message("QING_TraitDisk_Error_NoTrait".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            Trait targetTrait = diskComp.StoredTrait;

            // 检查1：目标是否已拥有该特性
            if (targetPawn.story.traits.HasTrait(targetTrait.def))
            {
                var existing = targetPawn.story.traits.allTraits.FirstOrDefault(t =>
                    t.def == targetTrait.def && t.Degree == targetTrait.Degree);
                if (existing != null)
                {
                    Messages.Message(
                        "QING_TraitDisk_AlreadyHasError".Translate(targetPawn.LabelShort, targetTrait.LabelCap),
                        targetPawn,
                        MessageTypeDefOf.RejectInput
                    );
                    return;
                }
            }

            // 检查2：是否有冲突特性
            var (hasConflict, conflictNames) = CheckConflict(targetPawn, targetTrait);
            if (hasConflict)
            {
                Messages.Message(
                    "QING_TraitDisk_ConflictError".Translate(targetTrait.LabelCap, conflictNames),
                    targetPawn,
                    MessageTypeDefOf.RejectInput,
                    historical: false
                );
                return;
            }

            // 通过所有检查，执行给予特性
            ApplyTraitToPawn(targetPawn, targetTrait);

            // 销毁道具
            parent.Destroy(DestroyMode.Vanish);
        }

        #region 冲突检测

        /// <summary>
        /// 检查目标是否与目标特性存在冲突
        /// 返回冲突状态和冲突特性名称列表
        /// </summary>
        private (bool hasConflict, string conflictNames) CheckConflict(Pawn target, Trait targetTrait)
        {
            List<string> conflicts = [];

            foreach (var existing in target.story.traits.allTraits)
            {
                // 同一特性不同度数
                if (existing.def == targetTrait.def && existing.Degree != targetTrait.Degree)
                {
                    conflicts.Add(existing.LabelCap.StripTags());
                    continue;
                }

                // 定义层面互斥
                if (existing.def.ConflictsWith(targetTrait.def) ||
                    targetTrait.def.ConflictsWith(existing.def))
                {
                    conflicts.Add(existing.LabelCap.StripTags());
                }
            }

            if (conflicts.Count > 0)
            {
                return (true, string.Join(", ", conflicts));
            }

            return (false, null);
        }

        #endregion

        #region 特性应用

        /// <summary>
        /// 将特性应用到目标Pawn
        /// 包含技能同步和强制热情处理
        /// </summary>
        private void ApplyTraitToPawn(Pawn target, Trait trait)
        {
            // 给予特性
            target.story.traits.GainTrait(trait, false);

            // 同步技能加成
            SyncSkillGains(target, trait);

            // 同步强制热情
            SyncForcedPassions(target, trait);

            // 视觉特效
            MoteMaker.MakeAttachedOverlay(target, ThingDefOf.Mote_ResurrectFlash, Vector3.zero);

            // 成功消息（注意：不使用PAWN_nameDef等代词，直接传递实际名称）
            Messages.Message(
                "QING_TraitDisk_SuccessMessage".Translate(target.LabelShort, trait.LabelCap),
                target,
                MessageTypeDefOf.PositiveEvent,
                historical: true
            );

            LogUtil.Message("[QING_Traits] 特性磁盘使用成功: " + target.LabelShort + " 获得了 " + trait.LabelCap);
        }

        /// <summary>
        /// 同步技能等级加成
        /// 参考特性突变剂实现
        /// </summary>
        private void SyncSkillGains(Pawn target, Trait trait)
        {
            var traitData = trait.CurrentData;
            if (traitData == null || traitData.skillGains == null || traitData.skillGains.Count == 0) return;

            if (target.skills == null) return;

            foreach (var skillGain in traitData.skillGains)
            {
                SkillRecord skill = target.skills.GetSkill(skillGain.skill);
                if (skill != null)
                {
                    skill.Level += skillGain.amount;
                }
            }
        }

        /// <summary>
        /// 同步强制热情
        /// 只提升一级，避免重复提升
        /// </summary>
        private void SyncForcedPassions(Pawn target, Trait trait)
        {
            if (trait.def.forcedPassions == null || trait.def.forcedPassions.Count == 0) return;
            if (target.skills == null) return;

            foreach (var skillDef in trait.def.forcedPassions)
            {
                SkillRecord skill = target.skills.GetSkill(skillDef);
                if (skill != null && skill.passion < Passion.Major)
                {
                    skill.passion++;
                }
            }
        }

        #endregion
    }

    /// <summary>
    /// 特性磁盘效果器属性定义
    /// </summary>
    public class CompProperties_TargetEffect_TraitDisk : CompProperties
    {
        public CompProperties_TargetEffect_TraitDisk()
        {
            compClass = typeof(CompTargetEffect_TraitDisk);
        }
    }
}
