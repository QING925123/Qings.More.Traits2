using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using QING_Traits.TraitRaritySystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性数据包组件属性
    /// 指定该数据包的稀有度级别（B/N/R/SR/SSR/UR）
    /// </summary>
    public class CompProperties_TraitDataPack : CompProperties
    {
        /// <summary> 稀有度类型 </summary>
        public RarityType rarity = RarityType.N;

        public CompProperties_TraitDataPack()
        {
            compClass = typeof(Comp_TraitDataPack);
        }
    }

    /// <summary>
    /// 特性数据包数据组件
    /// 负责从CompProperties读取稀有度并公开接口
    /// </summary>
    public class Comp_TraitDataPack : ThingComp
    {
        /// <summary> 该数据包的稀有度级别 </summary>
        public RarityType Rarity => Props.rarity;

        private CompProperties_TraitDataPack Props => (CompProperties_TraitDataPack)props;

        public override string CompInspectStringExtra()
        {
            try
            {
                var rarityDef = TraitRarityDefCache.GetRarityDef(Rarity);
                if (rarityDef != null && !string.IsNullOrEmpty(rarityDef.label))
                {
                    return "QING_TraitDataPack_RarityInfo".Translate(rarityDef.label.Colorize(rarityDef.GetColor()));
                }
            }
            catch
            {
                // 忽略显示异常
            }
            return null;
        }
    }

    /// <summary>
    /// 特性数据包效果组件属性
    /// </summary>
    public class CompProperties_TargetEffect_TraitDataPack : CompProperties
    {
        public CompProperties_TargetEffect_TraitDataPack()
        {
            compClass = typeof(CompTargetEffect_TraitDataPack);
        }
    }

    /// <summary>
    /// 特性数据包使用组件
    /// 使用流程与特性磁盘一致：选择道具→选择对象→走到对象面前使用
    /// </summary>
    public class CompUsable_TraitDataPack : CompUsable
    {
        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            if (extraTarget.Pawn == null) return;

            Pawn targetPawn = extraTarget.Pawn;

            AcceptanceReport acceptanceReport = CanBeUsedBy(targetPawn);
            if (!acceptanceReport.Accepted)
            {
                Messages.Message(acceptanceReport.Reason, MessageTypeDefOf.RejectInput);
                return;
            }

            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitMutate"), this.parent, targetPawn);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job);

            Messages.Message("QING_TraitDataPack_PrepareMessage".Translate(targetPawn.LabelShort), MessageTypeDefOf.NeutralEvent);
        }

        public virtual AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike)
                return "QING_TraitItem_HumanOnly".Translate();

            return true;
        }
    }

    /// <summary>
    /// 特性数据包效果组件
    /// 使用时必定获取一个随机的对应级别特性，且该特性的刷新率必须大于0
    /// </summary>
    public class CompTargetEffect_TraitDataPack : CompTargetEffect
    {
        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            if (!targetPawn.RaceProps.Humanlike)
            {
                Messages.Message("QING_TraitItem_HumanOnly".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // 获取稀有度
            var dataPack = parent.TryGetComp<Comp_TraitDataPack>();
            if (dataPack == null) return;

            RarityType rarity = dataPack.Rarity;

            // 找到符合条件的随机特性
            Trait trait = GenerateRandomTrait(rarity, targetPawn);
            if (trait == null)
            {
                Messages.Message("QING_TraitDataPack_NoTraitFound".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // 检查目标是否已拥有该特性
            if (targetPawn.story.traits.HasTrait(trait.def))
            {
                var existing = targetPawn.story.traits.allTraits.FirstOrDefault(t =>
                    t.def == trait.def && t.Degree == trait.Degree);
                if (existing != null)
                {
                    Messages.Message(
                        "QING_TraitDisk_AlreadyHasError".Translate(targetPawn.LabelShort, trait.LabelCap),
                        targetPawn,
                        MessageTypeDefOf.RejectInput
                    );
                    return;
                }
            }

            // 检查冲突
            var (hasConflict, conflictNames) = CheckConflict(targetPawn, trait);
            if (hasConflict)
            {
                Messages.Message(
                    "QING_TraitDisk_ConflictError".Translate(trait.LabelCap, conflictNames),
                    targetPawn,
                    MessageTypeDefOf.RejectInput,
                    historical: false
                );
                return;
            }

            // 通过检查，给予特性
            ApplyTraitToPawn(targetPawn, trait);

            // 销毁道具
            parent.Destroy(DestroyMode.Vanish);
        }

        /// <summary>
        /// 生成指定稀有度的随机特性
        /// 收集所有拥有该稀有度且commonality>0的特性，按权重随机选取
        /// </summary>
        private Trait GenerateRandomTrait(RarityType rarity, Pawn targetPawn)
        {
            var candidates = CollectValidTraitCandidates(rarity, targetPawn);

            if (candidates.Count == 0)
            {
                LogUtil.Warning($"[QING_Traits] 特性数据包生成失败：未找到稀有度 {rarity} 的有效特性候选");
                return null;
            }

            // 使用联机兼容的确定性权重随机选择，确保联机同步
            var (traitDef, data) = MPSafeRandom.SelectFromListByWeight(candidates,
                x => Qing_Mod.Settings.GetCommonality(x.def, x.data), null, "TraitDataPack");

            return new Trait(traitDef, data.degree);
        }

        /// <summary>
        /// 收集指定稀有度的有效特性候选
        /// 过滤条件：稀有度匹配、commonality>0、目标未拥有
        /// </summary>
        private List<(TraitDef def, TraitDegreeData data)> CollectValidTraitCandidates(RarityType rarity, Pawn targetPawn)
        {
            var result = new List<(TraitDef def, TraitDegreeData data)>();

            foreach (var traitDef in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                foreach (var degreeData in traitDef.degreeDatas)
                {
                    // 检查稀有度是否匹配
                    if (!IsTraitOfRarity(traitDef, degreeData, rarity)) continue;

                    // 检查commonality > 0
                    float comm = Qing_Mod.Settings.GetCommonality(traitDef, degreeData);
                    if (comm <= 0f) continue;

                    // 跳过目标已拥有的特性
                    if (targetPawn.story.traits.HasTrait(traitDef))
                    {
                        var existing = targetPawn.story.traits.allTraits
                            .FirstOrDefault(t => t.def == traitDef && t.Degree == degreeData.degree);
                        if (existing != null) continue;
                    }

                    result.Add((traitDef, degreeData));
                }
            }

            return result;
        }

        /// <summary>
        /// 判断特性是否为指定稀有度
        /// 使用与TraitColorLoader相同的优先级判断逻辑
        /// </summary>
        private bool IsTraitOfRarity(TraitDef traitDef, TraitDegreeData degreeData, RarityType targetRarity)
        {
            // 优先级1：特性的 TraitRarityExtension
            var extension = traitDef.GetModExtension<TraitRarityExtension>();
            if (extension != null)
            {
                return extension.rarity == targetRarity;
            }

            // 优先级2：TraitRarityListDef
            var rarityLists = DefDatabase<TraitRarityListDef>.AllDefs;
            foreach (var list in rarityLists)
            {
                // 检查所有的traitDefNames，看是否有此特性
                foreach (var entry in list.traitDefNames)
                {
                    string[] parts = entry.Split(':');
                    if (parts[0] != traitDef.defName) continue;

                    // 如果有指定degree
                    if (parts.Length >= 2)
                    {
                        if (int.TryParse(parts[1], out int degree) && degree == degreeData.degree)
                        {
                            return list.rarity == targetRarity;
                        }
                    }
                    else
                    {
                        // 没有指定degree，应用于所有degree
                        return list.rarity == targetRarity;
                    }
                }
            }

            // 优先级3：全局默认稀有度
            var defaultDef = TraitRarityDefaultDef.GetDefault();
            if (defaultDef != null)
            {
                return defaultDef.rarity == targetRarity;
            }

            return false;
        }

        private (bool hasConflict, string conflictNames) CheckConflict(Pawn target, Trait targetTrait)
        {
            List<string> conflicts = [];

            foreach (var existing in target.story.traits.allTraits)
            {
                if (existing.def == targetTrait.def && existing.Degree != targetTrait.Degree)
                {
                    conflicts.Add(existing.LabelCap.StripTags());
                    continue;
                }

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

        private void ApplyTraitToPawn(Pawn target, Trait trait)
        {
            target.story.traits.GainTrait(trait, false);

            SyncSkillGains(target, trait);
            SyncForcedPassions(target, trait);

            MoteMaker.MakeAttachedOverlay(target, ThingDefOf.Mote_ResurrectFlash, Vector3.zero);

            Messages.Message(
                "QING_TraitDataPack_SuccessMessage".Translate(target.LabelShort, trait.LabelCap),
                target,
                MessageTypeDefOf.PositiveEvent,
                historical: true
            );

            LogUtil.Message("[QING_Traits] 特性数据包使用成功: " + target.LabelShort + " 获得了 " + trait.LabelCap);
        }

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
    }
}
