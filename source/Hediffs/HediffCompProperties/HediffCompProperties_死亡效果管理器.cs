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
        /// 根据奖励类型生成对应状态标签
        /// </summary>
        private static string GetRewardLabel(TraitRewardConfig reward)
        {
            return reward.rewardType switch
            {
                // 爆炸：显示 半径+伤害
                TraitRewardType.Explosion => (string)"QING_DeathEffect_Explosion_Label".Translate(
                                        reward.explosionRadius.ToString("F1"),
                                        reward.explosionDamage.ToString()),
                // 范围内Hediff：显示 Hediff名+半径
                TraitRewardType.HediffInRadius => (string)"QING_DeathEffect_Status_Label".Translate(
                                        reward.hediffDef?.label ?? "Unknown",
                                        reward.targetRadius.ToString("F1")),
                // 范围内心情：显示 Thought名+倍率
                TraitRewardType.MoodInRadius => (string)"QING_DeathEffect_Mood_Label".Translate(
                                        (DefDatabase<ThoughtDef>.GetNamedSilentFail(reward.thoughtDef)?.label ?? "Unknown"),
                                        reward.moodMultiplier),
                // 视觉效果：显示 类型+半径
                TraitRewardType.VisualEffect => (string)"QING_DeathEffect_Visual_Label".Translate(
                                        reward.visualEffectType ?? "Gas",
                                        reward.visualEffectRadius.ToString("F1")),
                // 掉落物品：物品名×数量
                TraitRewardType.SpawnItem => reward.thingDef != null
                                        ? $"Drop:{reward.thingDef.label}×{reward.stackCount}"
                                        : "DropItem",
                TraitRewardType.Heal => "Heal",
                TraitRewardType.SoundPlay => reward.soundDef != null ? $"Sound:{reward.soundDef.label}" : "Sound",
                TraitRewardType.AbilityGive => "GiveAbility",
                TraitRewardType.HemogenGain => "Hemogen",
                TraitRewardType.Hediff => reward.hediffDef != null ? reward.hediffDef.label : "Hediff",
                TraitRewardType.Mood => "Mood",
                // 其余类型统一显示类型名
                _ => null,
            };
        }
    }
}
