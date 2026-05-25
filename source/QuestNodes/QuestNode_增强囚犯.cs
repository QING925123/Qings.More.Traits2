using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace QING_Traits
{
    public class QuestNode_EnhancePrisoner : QuestNode
    {
        public SlateRef<Site> site;
        public SlateRef<string> storeAs;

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

        private void ApplyGiftedTraits(Pawn pawn)
        {
            // 1. 构建 SR+ 总池：所有被等级系统识别、commonality > 0、等级为 SR 及以上的特性（不限前缀）
            var allDefs = DefDatabase<TraitDef>.AllDefsListForReading
                .Where(t => t.GetGenderSpecificCommonality(Gender.None) > 0)
                .ToList();

            var poolSR = allDefs.Where(t =>
                TraitRaritySystem.TraitColorLoader.GetTraitRarityType(t, 0) == TraitRaritySystem.RarityType.SR
            ).ToList();

            var poolSSR = allDefs.Where(t =>
                TraitRaritySystem.TraitColorLoader.GetTraitRarityType(t, 0) == TraitRaritySystem.RarityType.SSR
            ).ToList();

            var poolUR = allDefs.Where(t =>
                TraitRaritySystem.TraitColorLoader.GetTraitRarityType(t, 0) == TraitRaritySystem.RarityType.UR
            ).ToList();

            // 合并为 SR+ 总池，用于统一抽取
            var poolAllSRPlus = new List<TraitDef>(poolSR.Count + poolSSR.Count + poolUR.Count);
            poolAllSRPlus.AddRange(poolSR);
            poolAllSRPlus.AddRange(poolSSR);
            poolAllSRPlus.AddRange(poolUR);

            LogUtil.Message($"[QING特性任务] 特性池初始化（等级体系·SR+） - SR: {poolSR.Count}, SSR: {poolSSR.Count}, UR: {poolUR.Count}, 总计: {poolAllSRPlus.Count}");

            List<string> addedTraits = [];

            // 2. 三次判定，递减阈值：100% → 30% → 10%
            for (int i = 1; i <= 3; i++)
            {
                float giveChance = i switch { 1 => 1.0f, 2 => 0.3f, 3 => 0.1f, _ => throw new NotImplementedException() };

                if (Rand.Value < giveChance)
                {
                    if (poolAllSRPlus.Count == 0)
                    {
                        LogUtil.Message($"[QING特性任务] 第 {i} 次判定成功但 SR+ 池已空，跳过。");
                        continue;
                    }

                    // 使用联机兼容的确定性随机选择，确保联机同步
                    TraitDef selectedDef = MPSafeRandom.SelectFromList(poolAllSRPlus, null, "EnhancePrisoner_SRPlus");
                    string tierLabel = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(selectedDef, 0).ToString();

                    int degree = 0;
                    if (!selectedDef.degreeDatas.NullOrEmpty())
                    {
                        // 使用联机兼容的确定性随机选择，确保联机同步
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

                    // 从总池和分级池中移除已选及其冲突特性
                    poolAllSRPlus.RemoveAll(t => t == selectedDef || (!selectedDef.conflictingTraits.NullOrEmpty() && selectedDef.conflictingTraits.Contains(t)));
                    RemoveFromPool(poolSR, selectedDef);
                    RemoveFromPool(poolSSR, selectedDef);
                    RemoveFromPool(poolUR, selectedDef);

                    LogUtil.Message($"[QING特性任务] 第 {i} 次判定成功 (阈值 {giveChance:P0}) -> {tierLabel} | 获得: {trait.LabelCap} | 剩余池: {poolAllSRPlus.Count}");
                }
                else
                {
                    LogUtil.Message($"[QING特性任务] 第 {i} 次判定失败 (阈值 {giveChance:P0}) -> 跳过。");
                }
            }

            LogUtil.Message($"[QING特性任务] 增强完成，共附加 {addedTraits.Count} 个特性: {(addedTraits.Count > 0 ? string.Join(", ", addedTraits) : "无")}");
        }

        private void RemoveFromPool(List<TraitDef> pool, TraitDef toRemove)
        {
            pool.Remove(toRemove);
            if (!toRemove.conflictingTraits.NullOrEmpty())
            {
                foreach (var conf in toRemove.conflictingTraits)
                {
                    pool.Remove(conf);
                }
            }
        }
    }
}