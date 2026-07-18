using System;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    // 精神力恢复组件的核心实现
    public class HediffComp_QING_PsychicRegen : HediffComp
    {
        // 获取组件属性
        public CompProperties_QING_PsychicRegen Props
        {
            get
            {
                return (CompProperties_QING_PsychicRegen)this.props;
            }
        }

        // 在状态面板上显示额外信息
        public override string CompTipStringExtra
        {
            get
            {
                // 计算恢复间隔（秒）
                float regenIntervalSeconds = Props.regenIntervalTicks / 60f;
                // 计算每秒恢复的精神力百分比（用于显示）
                _ = Props.psyfocusGainPerInterval / regenIntervalSeconds;

                // 构建额外信息字符串
                string extraInfo = "";
                extraInfo += "- " + "QING_PsychicRegen_RegenInterval".Translate(regenIntervalSeconds.ToString("F1")) + "\n";
                extraInfo += "- " + "QING_PsychicRegen_RegenAmount".Translate((Props.psyfocusGainPerInterval * 100f).ToString("F1")) + "\n";

                if (Props.onlyRegenBelowThreshold)
                {
                    extraInfo += "- " + "QING_PsychicRegen_RegenCondition_BelowThreshold".Translate((Props.regenThreshold * 100f).ToString("F0")) + "\n";
                }
                else
                {
                    extraInfo += "- " + "QING_PsychicRegen_RegenCondition_Always".Translate() + "\n";
                }

                return extraInfo;
            }
        }

        /// <summary>
        /// 每帧更新方法
        /// 
        /// 性能优化说明：
        /// - 使用 IsHashIntervalTick 替代手动计数器自增+比较
        /// - 99.98% 的 Tick 调用直接返回，零额外开销
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // ✅ 快速返回：使用框架内置的间隔检测替代手动计数器
            if (base.Pawn == null || base.Pawn.Dead) return;
            if (!base.Pawn.IsHashIntervalTick(Props.regenIntervalTicks)) return;

            ApplyPsychicRegen();
        }

        // 应用精神力恢复
        private void ApplyPsychicRegen()
        {
            // 检查 pawn 是否有 psychicEntropy 组件（即是否有心灵能力）
            if (base.Pawn.psychicEntropy != null)
            {
                // 检查是否只在精神力低于阈值时恢复
                bool shouldRegen = !Props.onlyRegenBelowThreshold ||
                                  base.Pawn.psychicEntropy.CurrentPsyfocus < Props.regenThreshold;

                if (shouldRegen)
                {
                    // 计算可添加的精神力值，确保不超过100%
                    float maxPossibleGain = 1f - base.Pawn.psychicEntropy.CurrentPsyfocus;
                    float actualGain = Mathf.Min(Props.psyfocusGainPerInterval, maxPossibleGain);

                    // 如果有可添加的精神力
                    if (actualGain > 0f)
                    {
                        // 直接添加精神力
                        base.Pawn.psychicEntropy.OffsetPsyfocusDirectly(actualGain);
                    }
                }
            }
        }
    }
}