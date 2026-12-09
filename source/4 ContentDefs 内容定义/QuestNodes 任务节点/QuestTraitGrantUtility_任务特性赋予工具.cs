using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 任务特性赋予工具
    /// 统一封装「按稀有度池抽取特性」与「按指定列表强制特性」两类逻辑，
    /// 供各任务节点（解救囚犯 / 保护贵宾等）复用，避免同种逻辑散落在多个节点里。
    /// 所有随机均走 MPSafeRandom，保证联机同步。
    /// </summary>
    internal static class QuestTraitGrantUtility
    {
        /// <summary>
        /// 构建稀有度池：优先取特性池 QING_Pool_Rarity_AtLeast_&lt;minTier&gt;，
        /// 池不存在或被筛空时回退到「全库按稀有度逐档收集」的内置逻辑。
        /// </summary>
        public static List<TraitDef> BuildRarityPool(TraitRaritySystem.RarityType minTier)
        {
            // ── 池优先 ─────────────────────────────────────────────────────
            // 一档一池：QING_Pool_Rarity_AtLeast_B/N/R/SR/SSR/UR，池里用一个
            // TraitPoolFilter_Rarity 的 <rarities> 把「该档及以上」列全。
            // 与下面的硬编码逻辑筛选口径等价（同样走刷新率 > 0 + 同一份稀有度来源），
            // 差别只在「谁说了算」：现在由 XML 里的池定义说了算，可以带标签、可以组合。
            string poolKey = "QING_Pool_Rarity_AtLeast_" + minTier;
            if (TraitPool.TraitPoolRegistry.GetPoolDef(poolKey) != null)
            {
                List<TraitDef> fromPool = TraitPool.TraitPoolUtility.GetTraitDefs(poolKey);
                if (fromPool.Count > 0)
                {
                    return fromPool;
                }

                LogUtil.Warning($"[QING任务] 特性池 {poolKey} 为空（可能所有特性刷新率都被设为 0），回退到内置稀有度筛选。");
            }

            // ── 兜底：池不存在或被筛空时走原逻辑 ──────────────────────────
            // 仅纳入对「无性别」情况仍有出现概率的特性，排除性别专属/被禁用的特性
            List<TraitDef> allDefs = DefDatabase<TraitDef>.AllDefsListForReading
                .Where(t => t.GetGenderSpecificCommonality(Gender.None) > 0)
                .ToList();

            List<TraitDef> pool = new List<TraitDef>();
            for (int tierVal = (int)minTier; tierVal <= (int)TraitRaritySystem.RarityType.UR; tierVal++)
            {
                TraitRaritySystem.RarityType tier = (TraitRaritySystem.RarityType)tierVal;
                foreach (TraitDef def in allDefs)
                {
                    if (TraitRaritySystem.TraitColorLoader.GetTraitRarityType(def, 0) == tier)
                    {
                        pool.Add(def);
                    }
                }
            }
            return pool;
        }

        /// <summary>
        /// 为 Pawn 赋予单个特性，并处理随机 degree、forcedPassions、skillGains。
        /// 若目标已拥有该特性、或与已有特性冲突，则跳过并返回 false。
        /// </summary>
        public static bool TryApplyTrait(Pawn pawn, TraitDef def, string context, int index = 0)
        {
            // 防御性空值检查
            if (pawn?.story?.traits == null || def == null)
            {
                return false;
            }

            // 已拥有则跳过
            if (pawn.story.traits.HasTrait(def))
            {
                return false;
            }

            // 与已有特性冲突则跳过（避免产生非法组合）
            if (!def.conflictingTraits.NullOrEmpty())
            {
                foreach (TraitDef conflict in def.conflictingTraits)
                {
                    if (conflict != null && pawn.story.traits.HasTrait(conflict))
                    {
                        return false;
                    }
                }
            }

            // 随机 degree（部分特性带分级，如 殉爆/高爆/毒爆 之外的度数化特性）
            int degree = 0;
            if (!def.degreeDatas.NullOrEmpty())
            {
                degree = MPSafeRandom.SelectFromList(def.degreeDatas, pawn, context + "_Degree", index).degree;
            }

            Trait trait = new Trait(def, degree);
            pawn.story.traits.GainTrait(trait);

            // 处理强制热情（forcedPassions）
            if (!def.forcedPassions.NullOrEmpty() && pawn.skills != null)
            {
                foreach (SkillDef passionDef in def.forcedPassions)
                {
                    SkillRecord record = pawn.skills.GetSkill(passionDef);
                    if (record != null)
                    {
                        record.passion = Passion.Major;
                    }
                }
            }

            // 处理技能增益（skillGains）
            var traitData = trait.CurrentData;
            if (traitData?.skillGains != null && traitData.skillGains.Count > 0 && pawn.skills != null)
            {
                foreach (SkillGain gain in traitData.skillGains)
                {
                    SkillRecord skill = pawn.skills.GetSkill(gain.skill);
                    if (skill != null)
                    {
                        skill.Level += gain.amount;
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// 按稀有度池依次抽取特性（rollChances 第一项通常为 1.0，即保底必中）。
        /// 已选特性及其冲突特性会从池中移除，池空时自动跳过后续抽取。
        /// </summary>
        public static void GrantRarityTraits(Pawn pawn, TraitRaritySystem.RarityType minTier, List<float> rollChances, string contextPrefix)
        {
            if (pawn == null)
            {
                return;
            }

            // 保底档位兜底：低于 SR 的档位不参与任务抽取
            if (minTier < TraitRaritySystem.RarityType.SR)
            {
                LogUtil.Warning($"[QING任务] 保底档位配置无效({minTier})，已回退为 SR。");
                minTier = TraitRaritySystem.RarityType.SR;
            }
            if (rollChances.NullOrEmpty())
            {
                rollChances = new List<float> { 1f };
            }

            List<TraitDef> pool = BuildRarityPool(minTier);
            LogUtil.Message($"[QING任务] 稀有特性池初始化（保底 {minTier}）总计: {pool.Count}");

            int added = 0;
            for (int i = 0; i < rollChances.Count; i++)
            {
                float chance = rollChances[i];
                if (chance <= 0f)
                {
                    continue;
                }

                // 联机兼容的确定性随机判定，context 带循环变量 i 保证各次判定种子不同
                if (!MPSafeRandom.Chance(chance, pawn, contextPrefix + "_Give_Try", i))
                {
                    continue;
                }
                if (pool.Count == 0)
                {
                    continue;
                }

                TraitDef selected = MPSafeRandom.SelectFromList(pool, pawn, contextPrefix + "_Select", i);
                if (selected == null)
                {
                    continue;
                }

                if (TryApplyTrait(pawn, selected, contextPrefix, i))
                {
                    added++;
                    string tierLabel = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(selected, 0).ToString();
                    LogUtil.Message($"[QING任务] 第 {i + 1} 次抽取成功 (阈值 {chance:P0}) -> {tierLabel} | 获得: {selected.LabelCap}");
                }

                // 从池中移除已选及其冲突特性，避免重复/冲突
                pool.RemoveAll(t => t == selected ||
                    (!selected.conflictingTraits.NullOrEmpty() && selected.conflictingTraits.Contains(t)));
            }
            LogUtil.Message($"[QING任务] 稀有特性赋予完成，共附加 {added} 个。");
        }

        /// <summary>
        /// 按指定特性列表批量赋予敌人特性。
        /// mode = All 时全员统一施加；mode = RandomSubset 时每个特性按 subsetChance 逐个体判定。
        /// </summary>
        public static void ApplyForcedTraits(Pawn pawn, List<TraitDef> traits, QING_TraitApplyMode mode, float subsetChance, string contextPrefix)
        {
            if (pawn == null || traits.NullOrEmpty())
            {
                return;
            }

            for (int i = 0; i < traits.Count; i++)
            {
                TraitDef def = traits[i];
                if (def == null)
                {
                    continue;
                }

                if (mode == QING_TraitApplyMode.RandomSubset)
                {
                    // 联机兼容的确定性随机：每个特性、每个个体独立判定
                    if (!MPSafeRandom.Chance(subsetChance, pawn, contextPrefix + "_Subset", i))
                    {
                        continue;
                    }
                }
                TryApplyTrait(pawn, def, contextPrefix, i);
            }
        }
    }
}