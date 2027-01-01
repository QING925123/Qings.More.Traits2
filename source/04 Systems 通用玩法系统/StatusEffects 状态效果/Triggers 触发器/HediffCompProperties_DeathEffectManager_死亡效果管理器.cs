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

        /// <summary>
        /// 触发后是否移除本状态（一次性开关）。
        ///
        /// true  = 死亡效果执行完毕后，把本 Hediff 从角色身上移除；
        ///         复活/复苏类效果因此只生效一次，不会出现
        ///         「死后复活 → 再死 → 再复活」的无限循环。
        /// false = 保留状态（原行为）。
        ///
        /// XML 写法：&lt;removeSelfOnTrigger&gt;true&lt;/removeSelfOnTrigger&gt;
        /// </summary>
        public bool removeSelfOnTrigger = false;

        /// <summary>
        /// 触发后是否移除「挂载本 Hediff 的来源特性」（一次性开关）。
        ///
        /// true  = 死亡效果执行完毕后，把当初挂载本 Hediff 的那个特性从角色身上移除。
        ///         适用场景：特性赋予的是一次性尸变 / 畸变效果 —— 效果既已触发，
        ///         特性本身就不该继续留在角色身上（例如死亡化为蹒跚者，若特性保留，
        ///         复活后可能再次尸变）。
        ///         移除特性时，特性框架会自动收回它挂载的全部 Hediff，
        ///         与本开关形成双重保险（幂等）。
        /// false = 保留特性（原行为）。
        ///
        /// 【来源如何确定】特性系统在挂载 Hediff 时会动态注入 HediffComp_TraitSource，
        /// 其 sourceTraitDef 精确记录来源特性，因此只移除真正挂载本 Hediff 的那一个特性，
        /// 不会误伤其他特性；若来源标记缺失（旧存档 / 被非特性途径挂载），
        /// 则退化为遍历角色特性、反查其 TraitHediffExtension 是否挂载了本 Hediff。
        ///
        /// XML 写法：&lt;removeSourceTraitOnTrigger&gt;true&lt;/removeSourceTraitOnTrigger&gt;
        /// </summary>
        public bool removeSourceTraitOnTrigger = false;

        /// <summary>单一延迟复苏奖励绑定原尸体，成功后才按上述开关清理来源。</summary>
        public bool deferCleanupUntilCorpseRise = false;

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

                // 纯动画没有玩法半径，避免把内部序列名和默认三格范围写进状态提示。
                if (reward.rewardType == TraitRewardType.VisualEffect &&
                    string.Equals(reward.visualEffectType, "Sequence", System.StringComparison.OrdinalIgnoreCase))
                    continue;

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
