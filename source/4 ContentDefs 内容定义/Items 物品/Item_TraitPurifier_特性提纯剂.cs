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
    /// 特性提纯剂使用组件 - 继承自CompUsable，负责处理目标选择和使用触发
    /// 参考特性突变剂CompTraitMutationAccess的实现模式
    /// </summary>
    public class CompUsable_TraitPurifier : CompUsable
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

            // 使用自定义Job进行交互
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitMutate"), this.parent, targetPawn);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job);

            Messages.Message("QING_TraitPurifier_PrepareMessage".Translate(targetPawn.LabelShort), MessageTypeDefOf.NeutralEvent);
        }

        public virtual AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike)
                return "QING_TraitItem_HumanOnly".Translate();

            // 派系限制：只能对不敌对的目标使用
            if (p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer) && !p.IsPrisonerOfColony)
            {
                return "QING_TraitItem_NonHostileOnly".Translate();
            }

            return true;
        }
    }

    /// <summary>
    /// 特性提纯剂效果组件 - 继承自CompTargetEffect，负责实际的效果执行
    /// 功能：移除目标所有特性，并随机给予一个R级特性
    /// </summary>
    public class CompTargetEffect_TraitPurifier : CompTargetEffect
    {
        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            if (!targetPawn.RaceProps.Humanlike)
            {
                Messages.Message("QING_TraitItem_HumanOnly".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            // 外交惩罚
            if (targetPawn.Faction != null && targetPawn.Faction != Faction.OfPlayer && !targetPawn.Faction.HostileTo(Faction.OfPlayer))
            {
                if (!targetPawn.IsPrisonerOfColony)
                {
                    targetPawn.Faction.TryAffectGoodwillWith(Faction.OfPlayer, -60, true, true, HistoryEventDefOf.UsedHarmfulItem, targetPawn);
                }
            }

            // 移除所有特性
            RemoveAllTraits(targetPawn);

            // 随机给予一个R级特性
            Trait newTrait = GenerateRandomRTrait();
            if (newTrait != null)
            {
                ApplyTraitToPawn(targetPawn, newTrait);
            }
            else
            {
                Messages.Message("QING_TraitPurifier_NoRTraitFound".Translate(targetPawn.LabelShort), 
                    targetPawn, MessageTypeDefOf.RejectInput);
            }

            // 销毁道具
            parent.Destroy(DestroyMode.Vanish);
        }

        /// <summary>
        /// 移除目标的所有特性
        /// </summary>
        private void RemoveAllTraits(Pawn target)
        {
            if (target.story.traits.allTraits == null || target.story.traits.allTraits.Count == 0)
                return;

            // 收集所有要移除的特性（使用ToList创建副本，避免枚举时修改）
            var traitsToRemove = target.story.traits.allTraits.ToList();

            foreach (var trait in traitsToRemove)
            {
                target.story.traits.RemoveTrait(trait);
            }

            Messages.Message("QING_TraitPurifier_AllTraitsRemoved".Translate(target.LabelShort), 
                target, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>
        /// 生成随机R级特性
        /// </summary>
        private Trait GenerateRandomRTrait()
        {
            // ===== 优先走特性池 =====
            // 「只出 R 级」这一条由池的稀有度筛选器（QING_Pool_Rarity_R）负责，
            // 这里只负责「从池里抽 1 个」和 commonality 权重。
            string poolKey = (props as CompProperties_TargetEffect_TraitPurifier)?.traitPool;
            if (!poolKey.NullOrEmpty())
            {
                List<Trait> fromPool = TraitPool.TraitPoolQuery.DrawTraits(poolKey, 1, "TraitPurifier");
                if (fromPool.Count > 0)
                {
                    return fromPool[0];
                }

                LogUtil.Warning($"[QING_Traits] 特性提纯剂候选为空：池 {poolKey} 中没有可用特性（池可能被筛空或在设置里被关闭）");
                return null;
            }

            // ===== 未配置池：沿用原有的全库 R 级抽取逻辑 =====
            var candidates = CollectValidRTraitCandidates();

            if (candidates.Count == 0)
            {
                LogUtil.Warning("[QING_Traits] 特性提纯剂生成失败：未找到R级特性候选");
                return null;
            }

            // 使用联机兼容的确定性权重随机选择，确保联机同步
            var (traitDef, data) = MPSafeRandom.SelectFromListByWeight(candidates,
                x => Qing_Mod.Settings.GetCommonality(x.def, x.data), null, "TraitPurifier");

            return new Trait(traitDef, data.degree);
        }

        /// <summary>
        /// 收集有效的R级特性候选
        ///
        /// 稀有度判定统一走 TraitColorLoader.GetTraitRarityType，
        /// 与角色界面染色 / 排序按钮 / 数据包使用同一套逻辑（含用户自定义稀有度、degree 精确匹配）。
        /// 此前使用私有 IsTraitOfRarity 与 UI 判定不一致，且忽略自定义稀有度。
        /// </summary>
        private List<(TraitDef def, TraitDegreeData data)> CollectValidRTraitCandidates()
        {
            var result = new List<(TraitDef def, TraitDegreeData data)>();

            foreach (var traitDef in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                foreach (var degreeData in traitDef.degreeDatas)
                {
                    // 检查稀有度是否为R（统一判定入口）
                    if (TraitColorLoader.GetTraitRarityType(traitDef, degreeData.degree) != RarityType.R) continue;

                    // 检查commonality > 0
                    float comm = Qing_Mod.Settings.GetCommonality(traitDef, degreeData);
                    if (comm <= 0f) continue;

                    result.Add((traitDef, degreeData));
                }
            }

            return result;
        }

        /// <summary>
        /// 将特性应用到目标Pawn
        /// </summary>
        private void ApplyTraitToPawn(Pawn target, Trait trait)
        {
            target.story.traits.GainTrait(trait, false);

            SyncSkillGains(target, trait);
            SyncForcedPassions(target, trait);

            MoteMaker.MakeAttachedOverlay(target, ThingDefOf.Mote_ResurrectFlash, Vector3.zero);

            Messages.Message(
                "QING_TraitPurifier_SuccessMessage".Translate(target.LabelShort, trait.LabelCap),
                target,
                MessageTypeDefOf.PositiveEvent,
                historical: true
            );

            LogUtil.Message("[QING_Traits] 特性提纯剂使用成功: " + target.LabelShort + " 获得了 " + trait.LabelCap);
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

    /// <summary>
    /// 特性提纯剂使用组件属性
    /// </summary>
    public class CompProperties_Usable_TraitPurifier : CompProperties
    {
        public CompProperties_Usable_TraitPurifier()
        {
            compClass = typeof(CompUsable_TraitPurifier);
        }
    }

    /// <summary>
    /// 特性提纯剂效果组件属性
    /// </summary>
    public class CompProperties_TargetEffect_TraitPurifier : CompProperties
    {
        /// <summary>
        /// 出货来源的池 key（对应 QING_PoolDef 的 defName，或标签池 key「QING_Pool_Tag:标签名」）。
        ///
        /// 【留空 = 保持旧行为】
        /// 不填时仍走「全库 × 每档 degree、稀有度 == R、commonality &gt; 0」的老逻辑。
        /// 填了则完全交给特性池系统，「只出 R 级」这类条件由池的稀有度筛选器负责，
        /// 本类不再做任何 Def 级筛选。
        /// </summary>
        public string traitPool;

        public CompProperties_TargetEffect_TraitPurifier()
        {
            compClass = typeof(CompTargetEffect_TraitPurifier);
        }
    }
}
