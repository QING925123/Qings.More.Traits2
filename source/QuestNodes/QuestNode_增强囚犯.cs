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
            // 1. 初始化池子，按稀有度分类
            var allQingDefs = DefDatabase<TraitDef>.AllDefsListForReading
                .Where(t => t.defName.StartsWith("QING_"))
                .ToList();

            // UR: <= 0.02
            var poolUR = allQingDefs.Where(t =>
            {
                float c = t.GetGenderSpecificCommonality(Gender.None);
                return c > 0 && c <= 0.02f;
            }).ToList();

            // SSR: 0.02 < x <= 0.05
            var poolSSR = allQingDefs.Where(t =>
            {
                float c = t.GetGenderSpecificCommonality(Gender.None);
                return c > 0.02f && c <= 0.05f;
            }).ToList();

            // SR: 0.05 < x <= 0.15
            var poolSR = allQingDefs.Where(t =>
            {
                float c = t.GetGenderSpecificCommonality(Gender.None);
                return c > 0.05f && c <= 0.15f;
            }).ToList();

            // Others: > 0.15 (普通/劣等) - 作为最终保底
            var poolOthers = allQingDefs.Except(poolUR).Except(poolSSR).Except(poolSR).ToList();

            LogUtil.Message($"[QING特性任务] 特性池初始化 - UR: {poolUR.Count}, SSR: {poolSSR.Count}, SR: {poolSR.Count}, Others: {poolOthers.Count}");

            List<string> addedTraits = [];
            float giveChance = 1.0f; // 第一个 100% 给

            for (int i = 1; i <= 4; i++)
            {
                // 使用联机兼容的确定性随机数，确保联机同步（任务节点使用固定种子）
                if (MPSafeRandom.Value(null, "EnhancePrisoner_Give") < giveChance)
                {
                    TraitDef selectedDef = null;
                    string tierLabel = "";

                    // 使用联机兼容的确定性随机数，确保联机同步
                    float tierRoll = MPSafeRandom.Value(null, "EnhancePrisoner_Tier");

                    if (tierRoll < 0.6f) // 60% SR
                    {
                        if (poolSR.Count > 0) { selectedDef = poolSR.RandomElement(); tierLabel = "SR"; }
                        else if (poolSSR.Count > 0) { selectedDef = poolSSR.RandomElement(); tierLabel = "SSR (SR补位)"; }
                        else if (poolUR.Count > 0) { selectedDef = poolUR.RandomElement(); tierLabel = "UR (SR补位)"; }
                    }
                    else if (tierRoll < 0.9f) // 30% SSR
                    {
                        if (poolSSR.Count > 0) { selectedDef = poolSSR.RandomElement(); tierLabel = "SSR"; }
                        else if (poolSR.Count > 0) { selectedDef = poolSR.RandomElement(); tierLabel = "SR (SSR补位)"; }
                        else if (poolUR.Count > 0) { selectedDef = poolUR.RandomElement(); tierLabel = "UR (SSR补位)"; }
                    }
                    else // 10% UR
                    {
                        if (poolUR.Count > 0) { selectedDef = poolUR.RandomElement(); tierLabel = "UR"; }
                        else if (poolSSR.Count > 0) { selectedDef = poolSSR.RandomElement(); tierLabel = "SSR (UR补位)"; }
                        else if (poolSR.Count > 0) { selectedDef = poolSR.RandomElement(); tierLabel = "SR (UR补位)"; }
                    }

                    // 最终保底机制：如果稀有特性都抽完了，尝试从普通池抽取
                    if (selectedDef == null && poolOthers.Count > 0)
                    {
                        selectedDef = poolOthers.RandomElement();
                        tierLabel = "Common (全保底)";
                    }

                    if (selectedDef != null)
                    {
                        // 赋予特性
                        int degree = 0;
                        if (!selectedDef.degreeDatas.NullOrEmpty())
                        {
                            degree = selectedDef.degreeDatas.RandomElement().degree;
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
                        if (traitData != null && traitData.skillGains != null && traitData.skillGains.Count > 0)
                        {
                            foreach (var skillGain in traitData.skillGains)
                            {
                                if (pawn.skills != null)
                                {
                                    SkillRecord skill = pawn.skills.GetSkill(skillGain.skill);
                                    if (skill != null)
                                    {
                                        skill.Level += skillGain.amount;
                                    }
                                }
                            }
                        }

                        // 从所有池子中移除已选及其冲突
                        RemoveFromPool(poolUR, selectedDef);
                        RemoveFromPool(poolSSR, selectedDef);
                        RemoveFromPool(poolSR, selectedDef);
                        RemoveFromPool(poolOthers, selectedDef);

                        LogUtil.Message($"[QING特性任务] 第 {i} 次判定成功 (阈值 {giveChance:P0}) | 稀有度随机: {tierRoll:F2} -> {tierLabel} | 获得: {trait.LabelCap}");

                        giveChance = 0.3f; // 后续几率降低
                    }
                    else
                    {
                        LogUtil.Message($"[QING特性任务] 所有特性池 (包括普通) 已空，无法继续生成。");
                        break;
                    }
                }
                else
                {
                    LogUtil.Message($"[QING特性任务] 第 {i} 次判定失败 (阈值 {giveChance:P0}) -> 结束。");
                    break;
                }
            }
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