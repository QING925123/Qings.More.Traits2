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
        /// 为囚犯附加稀有特性（保底档位及以上池抽取，可配置抽取次数与概率）。
        /// 具体逻辑已抽取到 QuestTraitGrantUtility，供「保护贵宾」等任务复用，此处保持原有行为不变。
        /// </summary>
        private void ApplyGiftedTraits(Pawn pawn)
        {
            QuestTraitGrantUtility.GrantRarityTraits(pawn, minTier, rollChances, "EnhancePrisoner");
        }
    }
}
