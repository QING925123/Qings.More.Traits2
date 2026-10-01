using System;
using Verse;
using RimWorld;
using System.Collections.Generic;
using System.Linq;

namespace QING_Traits
{
    /// <summary>
    /// 死亡效果管理器配置属性
    /// 已统一使用通用奖励系统（TraitRewardConfig），支持所有奖励类型
    /// </summary>
    public class HediffCompProperties_DeathEffectManager : HediffCompProperties
    {
        /// <summary>
        /// 死亡时触发的奖励列表
        /// 支持 Explosion / HediffInRadius / MoodInRadius / VisualEffect / SoundPlay /
        ///      SpawnItem / Heal / AbilityGive / HemogenGain 等全部通用奖励类型
        /// </summary>
        public List<TraitRewardConfig> rewards = [];

        /// <summary>
        /// 状态显示文本（可选，如果为空则自动生成）
        /// </summary>
        public string statusLabel = null;

        public HediffCompProperties_DeathEffectManager()
        {
            compClass = typeof(HediffComp_DeathEffectManager);
        }

        /// <summary>
        /// 获取状态显示文本
        /// 优先使用自定义 statusLabel，否则按奖励类型自动生成
        /// </summary>
        public string GetStatusLabel()
        {
            if (!statusLabel.NullOrEmpty())
            {
                return statusLabel;
            }

            // 自动生成状态文本
            if (rewards == null || rewards.Count == 0) return "";

            var labels = new List<string>();
            foreach (var reward in rewards)
            {
                if (reward == null || !reward.IsValid) continue;

                // 用传统语句避免 switch 表达式的类型推断问题
                string label = GetRewardLabel(reward);

                if (!label.NullOrEmpty())
                {
                    labels.Add(label);
                }
            }

            return labels.Count > 0 ? string.Join(" + ", labels) : "";
        }

        /// <summary>
        /// 生成奖励统一状态标签（收敛至 QING_TraitRewardExecutor.GetRewardLabel，词条见 QING_RewardLabels.xml）
        /// </summary>
        private static string GetRewardLabel(TraitRewardConfig reward)
        {
            return QING_TraitRewardExecutor.GetRewardLabel(reward);
        }
    }
}
