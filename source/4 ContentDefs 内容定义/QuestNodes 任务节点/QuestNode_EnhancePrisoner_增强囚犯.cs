using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 增强囚犯任务节点
    /// 在任务生成的 Site 中寻找自动生成的囚犯，并为其附加随机稀有特性
    /// 支持通过 XML 配置「保底档位」与「各次抽取概率」，供多个任务变体复用
    /// </summary>
    public class QuestNode_EnhancePrisoner : QuestNode
    {
        /// <summary>
        /// 目标地点（Site）
        /// </summary>
        public SlateRef<Site> site;

        /// <summary>
        /// 增强后 Pawn 在 Slate 中的存储键
        /// </summary>
        public SlateRef<string> storeAs;

        /// <summary>
        /// 保底稀有度档位（抽取池下限）
        /// SR → 池子为 SR/SSR/UR；SSR → 池子为 SSR/UR；UR → 池子仅为 UR
        /// </summary>
        public TraitRaritySystem.RarityType minTier = TraitRaritySystem.RarityType.SR;

        /// <summary>
        /// 各次抽取的成功概率列表（第一项通常为 1.0，即保底必中）
        /// 每次从「保底档位及以上」的总池中随机挑选；已选特性及其冲突特性会从池中移除，池空时自动跳过
        /// </summary>
        public List<float> rollChances = [1.0f, 0.3f, 0.1f];

        protected override bool TestRunInt(Slate slate) => true;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Site siteObj = site.GetValue(slate);

            if (siteObj == null)
            {
                LogUtil.Error("[QING特性任务] EnhancePrisoner: Site is null.");
                return;
            }

            // 1. 在 Site 中寻找囚犯
            Pawn victim = null;
            foreach (var part in siteObj.parts)
            {
                if (part.things != null && part.things.Any)
                {
                    victim = part.things.FirstOrDefault(t => t is Pawn) as Pawn;
                    if (victim != null) break;
                }
            }

            if (victim == null)
            {
                LogUtil.Error("[QING特性任务] 未在 Site 中找到任何自动生成的囚犯。请检查 SitePart 定义。");
                return;
            }

            LogUtil.Message($"[QING特性任务] 找到目标囚犯: {victim.LabelShort} (职业: {victim.KindLabel})");

            // 2. 赋予稀有特性
            ApplyGiftedTraits(victim);

            // 3. 将 Pawn 引用存回 Slate
            string key = storeAs.GetValue(slate);
            if (!string.IsNullOrEmpty(key))
            {
                slate.Set(key, victim);
            }
        }

        /// <summary>
        /// 为囚犯附加稀有特性（保底档位及以上池抽取，可配置抽取次数与概率）
        /// </summary>
        private void ApplyGiftedTraits(Pawn pawn)
        {
            // 防御：保底档位不合法或低于 SR 时回退为 SR（低于 SR 的档位不参与任务抽取）
            if (minTier < TraitRaritySystem.RarityType.SR)
            {
                LogUtil.Warning($"[QING特性任务] 保底档位配置无效({minTier})，已回退为 SR。");
                minTier = TraitRaritySystem.RarityType.SR;
            }

            // 1. 构建总池：所有被等级系统识别、commonality > 0、且稀有度不低于保底档位的特性
            var allDefs = DefDatabase<TraitDef>.AllDefsListForReading
                .Where(t => t.GetGenderSpecificCommonality(Gender.None) > 0)
                .ToList();

            List<TraitDef> poolAll = [];
            string tierStat = "";
            for (int tierVal = (int)minTier; tierVal <= (int)TraitRaritySystem.RarityType.UR; tierVal++)
            {
                var tier = (TraitRaritySystem.RarityType)tierVal;
                int count = 0;
                foreach (var def in allDefs)
                {
                    if (TraitRaritySystem.TraitColorLoader.GetTraitRarityType(def, 0) == tier)
                    {
                        poolAll.Add(def);
                        count++;
                    }
                }
                if (count > 0) tierStat += $"{tier}:{count} ";
            }

            LogUtil.Message($"[QING特性任务] 特性池初始化（保底 {minTier}） - {tierStat}总计: {poolAll.Count}");

            List<string> addedTraits = [];

            // 2. 按 rollChances 依次抽取（第一项为保底必中，后续为追加概率）
            for (int i = 0; i < rollChances.Count; i++)
            {
                float giveChance = rollChances[i];
                if (giveChance <= 0f) continue;

                // 联机兼容的确定性随机判定，context 带循环变量 i 保证各次判定种子不同
                if (MPSafeRandom.Chance(giveChance, pawn, "EnhancePrisoner_Give_Try" + i))
                {
                    if (poolAll.Count == 0)
                    {
                        LogUtil.Message($"[QING特性任务] 第 {i + 1} 次判定成功但总池已空，跳过。");
                        continue;
                    }

                    // 联机兼容的确定性随机选择，确保联机同步
                    TraitDef selectedDef = MPSafeRandom.SelectFromList(poolAll, null, "EnhancePrisoner_Select" + i);
                    string tierLabel = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(selectedDef, 0).ToString();

                    int degree = 0;
                    if (!selectedDef.degreeDatas.NullOrEmpty())
                    {
                        // 联机兼容的确定性随机选择，确保联机同步
                        degree = MPSafeRandom.SelectFromList(selectedDef.degreeDatas, null, "EnhancePrisoner_Degree").degree;
                    }

                    Trait trait = new(selectedDef, degree);
                    pawn.story.traits.GainTrait(trait);
                    addedTraits.Add($"{trait.LabelCap}({tierLabel})");

                    // 处理强制热情 (forcedPassions)
                    if (!selectedDef.forcedPassions.NullOrEmpty() && pawn.skills != null)
                    {
                        foreach (var passionDef in selectedDef.forcedPassions)
                        {
                            SkillRecord skillRecord = pawn.skills.GetSkill(passionDef);
                            if (skillRecord != null)
                            {
                                skillRecord.passion = Passion.Major;
                            }
                        }
                    }

                    // 处理技能增益 (skillGains)
                    var traitData = trait.CurrentData;
                    if (traitData != null && traitData.skillGains != null && traitData.skillGains.Count > 0 && pawn.skills != null)
                    {
                        foreach (var skillGain in traitData.skillGains)
                        {
                            SkillRecord skill = pawn.skills.GetSkill(skillGain.skill);
                            if (skill != null)
                            {
                                skill.Level += skillGain.amount;
                            }
                        }
                    }

                    // 从总池中移除已选及其冲突特性
                    poolAll.RemoveAll(t => t == selectedDef || (!selectedDef.conflictingTraits.NullOrEmpty() && selectedDef.conflictingTraits.Contains(t)));

                    LogUtil.Message($"[QING特性任务] 第 {i + 1} 次判定成功 (阈值 {giveChance:P0}) -> {tierLabel} | 获得: {trait.LabelCap} | 剩余池: {poolAll.Count}");
                }
                else
                {
                    LogUtil.Message($"[QING特性任务] 第 {i + 1} 次判定失败 (阈值 {giveChance:P0}) -> 跳过。");
                }
            }

            LogUtil.Message($"[QING特性任务] 增强完成，共附加 {addedTraits.Count} 个特性: {(addedTraits.Count > 0 ? string.Join(", ", addedTraits) : "无")}");
        }
    }
}
