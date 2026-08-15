using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 层级衰减计时器 —— 组件
    ///
    /// 对宿主可堆叠层级状态（Hediff_QING_Level）执行逐层衰减：
    ///   - 每层持续时间走完 → 调用 ChangeLevel(-1)，随后重置计时器
    ///   - 层数降到 0 → 由宿主 ShouldRemove 自动移除
    ///   - 升层时（实现 IHediffCompLevelChanged）按 resetTimerOnLevelUp 重置计时
    ///
    /// 实现机制参考原版 HediffComp_Disappears：CompPostTick 逐 tick 递减，
    /// CompLabelInBracketsExtra 显示剩余时间，CompExposeData 存档。
    /// </summary>
    public class HediffComp_QING_LevelTimer : HediffComp, IHediffCompLevelChanged
    {
        /// <summary>强类型配置引用</summary>
        public HediffCompProperties_QING_LevelTimer Props => (HediffCompProperties_QING_LevelTimer)props;

        /// <summary>当前计时器剩余 tick</summary>
        private int ticksRemaining;

        /// <summary>当前这一层的总时长（用于存档还原）</summary>
        private int currentDuration;

        /// <summary>组件创建时初始化计时器</summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            ResetTimer();
        }

        /// <summary>
        /// 每 tick 递减；到时 -1 层并重置计时（0 层时由宿主自动移除）
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 防御性检查：宿主必须是可堆叠层级状态
            if (!(parent is Hediff_QING_Level levelHediff)) return;
            if (levelHediff.level <= 0) return;

            ticksRemaining--;
            if (ticksRemaining > 0) return;

            // 本层时间耗尽：-1 层（内部会通知所有监听组件）
            levelHediff.ChangeLevel(-1);

            // 若未降为 0（未被移除），重置计时器进入下一层倒计时
            if (!levelHediff.ShouldRemove)
            {
                ResetTimer();
            }
        }

        /// <summary>
        /// 健康标签括号内显示当前层剩余时间（如「12时」）
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (!Props.showRemainingTime) return null;
                return ticksRemaining.ToStringTicksToPeriod(
                    allowSeconds: true, shortForm: true, canUseDecimals: true,
                    allowYears: true, false);
            }
        }

        /// <summary>
        /// 层级变化回调（IHediffCompLevelChanged）：
        /// 层数上升时按配置重置计时器，实现"每层独立计时"。
        /// </summary>
        public void OnLevelChanged(int oldLevel, int newLevel)
        {
            if (Props.resetTimerOnLevelUp && newLevel > oldLevel)
            {
                ResetTimer();
            }
        }

        /// <summary>
        /// 重置计时器：为本层重新抽取时长
        /// </summary>
        private void ResetTimer()
        {
            currentDuration = Props.ticksPerLevel.RandomInRange;
            ticksRemaining = currentDuration;
        }

        /// <summary>存档/读档：保存计时状态</summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", 0);
            Scribe_Values.Look(ref currentDuration, "currentDuration", 0);
        }
    }
}
