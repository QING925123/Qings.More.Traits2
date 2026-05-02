using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.Hediffs
{
    /// <summary>
    /// 带进度条的Hediff基类
    /// 
    /// 设计目标：
    /// 1. 提供标准化的进度值管理（0~MaxValue）
    /// 2. 内置递减收益算法防止后期数值膨胀（参考Evolutionary Gene）
    /// 3. 进度变化时自动联动Stage缓存刷新
    /// 4. 支持归一化访问便于百分比显示和插值计算
    /// 
    /// 适用场景：
    /// - 成长型特性（如：经验积累→能力提升）
    /// - 蓄力型特性（如：充能→释放技能）
    /// - 衰减型特性（如：药效递减→消失）
    /// - 耐久型特性（如：护盾能量→耗尽后冷却）
    /// 
    /// 继承关系：
    /// QING_HediffBase (父类)
    ///   └── QING_HediffWithProgress (本类)
    /// 
    /// 核心算法说明（递减收益）：
    /// 公式: effect = maxEffect × (progress/maxProgress)^exponent
    /// 默认exponent=0.5（平方根），特点：
    ///   - 前10%进度 → 获得31.6%效果（前期增长快，鼓励新手）
    ///   - 前50%进度 → 获得70.7%效果（中期效率适中）
    ///   - 后90%进度 → 获得94.9%效果（后期边际递减）
    ///   - 永远不会超过maxEffect（硬上限保证平衡）
    /// 
    /// 示例用法：
    /// public class CombatExperienceHediff : QING_HediffWithProgress
    /// {
    ///     public CombatExperienceHediff()
    ///     {
    ///         MaxValue = 100f;
    ///         diminishingExponent = 0.5f;
    ///     }
    ///     
    ///     public void OnDamageDealt(float damage)
    ///     {
    ///         AddProgress(damage * 0.1f);
    ///     }
    ///     
    ///     protected override HediffStage CalculateDynamicStage(HediffStage base)
    ///     {
    ///         var stage = new HediffStage();
    ///         float meleeBonus = ApplyDiminishingReturns(Progress, 0.4f);
    ///         if (meleeBonus > 0.001f)
    ///             stage.capMods.Add(new PawnCapacityModifier { ... offset = meleeBonus });
    ///         return stage;
    ///     }
    /// }
    /// </summary>
    public abstract class QING_HediffWithProgress : QING_HediffBase
    {
        #region 进度字段

        private float progressValue = 0f;
        private float maxValue = 100f;

        #endregion

        #region 递减收益配置

        protected float diminishingExponent = 0.5f;

        #endregion

        #region 属性访问

        public float Progress
        {
            get => progressValue;
            protected set
            {
                float oldValue = progressValue;
                progressValue = Mathf.Clamp(value, 0f, maxValue);

                if (!Mathf.Approximately(oldValue, progressValue))
                {
                    InvalidateStageCache();
                    OnProgressChanged(oldValue, progressValue);
                }
            }
        }

        public float MaxValue
        {
            get => maxValue;
            protected set => maxValue = Mathf.Max(1f, value);
        }

        public float ProgressNormalized => MaxValue > 0f ? Progress / MaxValue : 0f;

        #endregion

        #region 进度操作API

        public void AddProgress(float amount)
        {
            if (amount == 0f) return;
            Progress += amount;
        }

        public void SetProgress(float value)
        {
            Progress = value;
        }

        public void ResetProgress()
        {
            Progress = 0f;
        }

        public void SetMaxValue(float newMax)
        {
            if (newMax <= 0f) return;

            float oldMax = MaxValue;
            MaxValue = newMax;

            if (!Mathf.Approximately(oldMax, newMax))
            {
                float normalizedOldProgress = oldMax > 0f ? Progress / oldMax : 0f;
                Progress = normalizedOldProgress * newMax;
            }
        }

        #endregion

        #region 递减收益计算

        /// <summary>
        /// 应用递减收益计算实际效果值
        /// 
        /// 算法公式：result = maxEffect × (rawProgress / maxProgress) ^ exponent
        /// 
        /// 参数说明：
        /// - rawProgress: 当前原始进度值（通常传入Progress属性）
        /// - maxEffect: 该属性的最大可能效果值（如最大加成0.3表示+30%）
        /// 
        /// 返回值：
        /// - 应用递减后的实际效果值（0 ~ maxEffect之间）
        /// 
        /// 不同exponent值的特性：
        /// - 0.3: 强递减（适合高效果特性，快速饱和）
        /// - 0.5: 中递减（默认，平衡型，平方根曲线）
        /// - 0.8: 弱递减（接近线性，温和型）
        /// - 1.0: 无递减（纯线性，不推荐用于长期成长系统）
        /// 
        /// 参考来源：Evolutionary Gene模组的diminishingReturnsExponent系统
        /// </summary>
        protected float ApplyDiminishingReturns(float rawProgress, float maxEffect)
        {
            if (maxEffect <= 0f) return 0f;
            if (MaxValue <= 0f) return 0f;

            float normalized = Mathf.Clamp01(rawProgress / MaxValue);
            return maxEffect * Mathf.Pow(normalized, diminishingExponent);
        }

        /// <summary>
        /// 获取当前进度的效果百分比（0.0 ~ 1.0）
        /// 已自动应用递减收益算法
        /// </summary>
        public float GetEffectFactor()
        {
            return ApplyDiminishingReturns(Progress, 1f);
        }

        #endregion

        #region 钩子方法

        protected virtual void OnProgressChanged(float oldValue, float newValue)
        {
        }

        #endregion

        #region 序列化

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref progressValue, "qingProgress", 0f);
            Scribe_Values.Look(ref maxValue, "qingMaxProgress", 100f);
            Scribe_Values.Look(ref diminishingExponent, "qingDiminishingExp", 0.5f);
        }

        #endregion
    }
}
