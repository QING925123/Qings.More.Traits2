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

        /// <summary>
        /// 出货来源的池 key（对应 QING_PoolDef 的 defName，或标签池 key「QING_Pool_Tag:标签名」）。
        ///
        /// 【留空 = 按稀有度自动映射】
        /// 不填时按 rarity 自动取 QING_Pool_Rarity_&lt;档位&gt;（例如 rarity=SR → QING_Pool_Rarity_SR）；
        /// 若该池不存在（如 rarity 为 Unset），自动退回旧的硬编码逻辑，不会刷不出东西。
        /// </summary>
        public string traitPool;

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

        /// <summary>
        /// 解析出货来源池 key：
        /// 优先用 XML 里的 traitPool；没配就按稀有度自动映射到 QING_Pool_Rarity_&lt;档位&gt;。
        /// 返回 null 表示「没有可用的池」，调用方应退回旧的硬编码抽取逻辑。
        /// </summary>
        public string ResolvePoolKey()
        {
            string configured = Props.traitPool;
            if (!configured.NullOrEmpty())
            {
                return configured;
            }

            string autoKey = "QING_Pool_Rarity_" + Rarity;
            // 池不存在时返回 null，避免把「池名打错/档位无池」变成「永远刷不出东西」
            return TraitPool.TraitPoolRegistry.GetPoolDef(autoKey) != null ? autoKey : null;
        }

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
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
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
            // ===== 优先走特性池 =====
            // 「只出某一档」由池的稀有度筛选器负责（QING_Pool_Rarity_<档位>），
            // 这里保留 Pawn 级适配：已拥有 / 与现有特性冲突的排除，等价于旧候选阶段的过滤。
            Comp_TraitDataPack dataPackComp = parent.TryGetComp<Comp_TraitDataPack>();
            string poolKey = dataPackComp?.ResolvePoolKey();
            if (!poolKey.NullOrEmpty())
            {
                List<Trait> fromPool = TraitPool.TraitPoolQuery.DrawTraits(
                    targetPawn, poolKey, 1, TraitPool.TraitFitMode.Minimal, "TraitDataPack");
                if (fromPool.Count > 0)
                {
                    return fromPool[0];
                }

                LogUtil.Warning($"特性数据包生成失败：池 {poolKey} 中没有适配目标的有效特性候选");
                return null;
            }

            // ===== 没有可用池：沿用原有的硬编码抽取逻辑 =====
            var candidates = CollectValidTraitCandidates(rarity, targetPawn);

            if (candidates.Count == 0)
            {
                LogUtil.Warning($"特性数据包生成失败：未找到稀有度 {rarity} 的有效特性候选");
                return null;
            }

            // 使用联机兼容的确定性权重随机选择，确保联机同步
            var (traitDef, data) = MPSafeRandom.SelectFromListByWeight(candidates,
                x => Qing_Mod.Settings.GetCommonality(x.def, x.data), null, "TraitDataPack");

            return new Trait(traitDef, data.degree);
        }

        /// <summary>
        /// 收集指定稀有度的有效特性候选
        /// 过滤条件：稀有度匹配、commonality>0、目标未拥有、与目标现有特性不冲突
        ///
        /// 关键修复：
        /// 1. 稀有度判定统一走 TraitColorLoader.GetTraitRarityType，
        ///    与角色界面染色 / 排序按钮使用同一套逻辑（含用户自定义稀有度、degree 精确匹配），
        ///    避免此前私有 IsTraitOfRarity 与 UI 判定不一致导致“SR 包刷出 R 级特性”。
        /// 2. 在候选阶段就剔除与目标冲突的特性。
        ///    此前不冲突过滤，导致抽中冲突特性后 DoEffectOn 才 abort —— 高等级池（如 UR 仅 22 个且互斥极多）
        ///    会因此频繁抽空，表现为“UR 数据包刷不出超凡智能/超逸绝尘”。
        /// </summary>
        private List<(TraitDef def, TraitDegreeData data)> CollectValidTraitCandidates(RarityType rarity, Pawn targetPawn)
        {
            var result = new List<(TraitDef def, TraitDegreeData data)>();

            foreach (var traitDef in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                foreach (var degreeData in traitDef.degreeDatas)
                {
                    // 检查稀有度是否匹配（统一判定入口，含用户自定义稀有度）
                    if (TraitColorLoader.GetTraitRarityType(traitDef, degreeData.degree) != rarity) continue;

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

                    // 候选阶段就过滤冲突特性，避免抽中即失败
                    var candidateTrait = new Trait(traitDef, degreeData.degree);
                    if (CheckConflict(targetPawn, candidateTrait).hasConflict) continue;

                    result.Add((traitDef, degreeData));
                }
            }

            return result;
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

            LogUtil.Message("特性数据包使用成功: " + target.LabelShort + " 获得了 " + trait.LabelCap);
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
