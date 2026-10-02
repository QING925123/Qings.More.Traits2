using System;
using RimWorld;
using Verse;

namespace QING_Traits.Hediffs
{
    /// <summary>
    /// QING_Traits 通用Hediff基类
    /// </summary>
    public abstract class QING_HediffBase : HediffWithComps
    {
        #region 缓存系统

        private HediffStage cachedStage;
        private int lastStageUpdateTick = -1;

        protected const int STAGE_CACHE_INTERVAL = 60;

        #endregion

        #region 动态Stage支持（核心功能）

        /// <summary>
        /// 重写CurStage以支持动态生成
        /// 子类可重写 CalculateDynamicStage() 方法实现实时属性变化
        /// </summary>
        public override HediffStage CurStage
        {
            get
            {
                HediffStage baseStage = base.CurStage;
                if (baseStage == null)
                {
                    return null;
                }

                int currentTick = Find.TickManager.TicksGame;

                if (cachedStage == null || currentTick - lastStageUpdateTick >= STAGE_CACHE_INTERVAL)
                {
                    lastStageUpdateTick = currentTick;
                    cachedStage = CalculateDynamicStage(baseStage);
                }

                return cachedStage;
            }
        }

        /// <summary>
        /// 计算动态Stage（子类重写此方法以自定义行为）
        /// 默认返回原始Stage，不做任何修改
        /// </summary>
        protected virtual HediffStage CalculateDynamicStage(HediffStage baseStage)
        {
            return baseStage;
        }

        /// <summary>
        /// 清除Stage缓存（当内部状态改变时调用）
        /// 例如：进度值变化、等级提升、状态转换等
        /// </summary>
        protected void InvalidateStageCache()
        {
            cachedStage = null;
            lastStageUpdateTick = -1;
        }

        /// <summary>
        /// 检查是否需要重新计算Stage
        /// 可用于子类的条件判断逻辑中
        /// </summary>
        protected bool ShouldRecalculateStage()
        {
            return Find.TickManager.TicksGame - lastStageUpdateTick >= STAGE_CACHE_INTERVAL;
        }

        #endregion

        #region 生命周期钩子

        /// <summary>
        /// Hediff首次添加到Pawn时触发
        /// 适用于：初始化内部状态、注册事件监听器、播放特效等
        /// </summary>
        public virtual void OnQINGPostAdd()
        {
        }

        /// <summary>
        /// Hediff被移除前触发
        /// 适用于：清理资源、注销事件监听器、保存最终状态等
        /// </summary>
        public virtual void OnQINGPreRemove()
        {
        }

        /// <summary>
        /// 每tick调用（需要子类显式启用）
        /// 警告：此方法性能敏感！仅在有实时需求时重写
        /// 默认空实现，避免不必要的开销
        /// </summary>
        public virtual void OnQINGTick()
        {
        }

        #endregion

        #region 序列化安全

        /// <summary>
        /// 序列化/反序列化数据
        /// 子类如需保存额外字段，应在此调用base之后添加
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
        }

        #endregion
    }
}
