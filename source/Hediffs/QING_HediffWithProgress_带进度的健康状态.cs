using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.Hediffs
{
    /// <summary>
    /// 带进度条的Hediff基类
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
