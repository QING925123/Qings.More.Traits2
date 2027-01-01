using RimWorld;
using Verse;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 毒舌特性互动工作器
    /// 处理毒舌特性的社交互动
    /// </summary>
    public class InteractionWorker_DS : InteractionWorker
    {
        internal const int OpinionBoundary = 50;
        internal const float LowWeight = 2f;
        internal const float HighWeight = 1.5f;
        /// <summary>
        /// 随机选择权重
        /// </summary>
        public override float RandomSelectionWeight(Pawn initiator, Pawn recipient)
        {
            // 检查initiator是否有毒舌特性（使用缓存系统优化）
            if (!QING_TraitCache.HasTrait(initiator, "QING_DS"))
                return 0f;

            // 检查两个Pawn是否相互认识
            if (!RelationsUtility.PawnsKnowEachOther(initiator, recipient))
                return 0f;

            // 获取initiator对recipient的好感度
            int opinion = initiator.relations.OpinionOf(recipient);

            // 根据好感度返回不同的互动权重
            if (opinion < OpinionBoundary)
                return LowWeight; // 负面互动权重
            else
                return HighWeight; // 正面互动权重
        }

        /// <summary>
        /// 互动完成后的处理
        /// </summary>
        public override void Interacted(Pawn initiator, Pawn recipient, List<RulePackDef> extraSentencePacks, out string letterText, out string letterLabel, out LetterDef letterDef, out LookTargets lookTargets)
        {
            base.Interacted(initiator, recipient, extraSentencePacks, out letterText, out letterLabel, out letterDef, out lookTargets);

            // 获取毒舌者对被嘲讽者的好感度
            int opinion = initiator.relations.OpinionOf(recipient);

            // 根据好感度添加不同的效果
            if (opinion < OpinionBoundary)
            {
                // 好感度低：添加负面的社交记忆和心情
                recipient.needs.mood?.thoughts.memories.TryGainMemory(ThoughtDef.Named("QING_DS_Taunted"), initiator);
            }
            else
            {
                // 好感度高：添加正面的心情评价
                recipient.needs.mood?.thoughts.memories.TryGainMemory(ThoughtDef.Named("QING_DS_SarcasticComment"));
            }
            
            // 为毒舌角色添加挖苦别人后的心情提升
            initiator.needs.mood?.thoughts.memories.TryGainMemory(ThoughtDef.Named("QING_DS_TauntJoy"));
        }
    }
}
