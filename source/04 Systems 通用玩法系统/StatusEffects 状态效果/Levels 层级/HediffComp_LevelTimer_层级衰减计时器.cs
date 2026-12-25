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

        /// <summary>
        /// 延迟衰减剩余 tick（decayDelayTicks）。
        /// 大于 0 时处于「延迟阶段」：只递减本值，不消耗 ticksRemaining。
        /// </summary>
        private int delayRemaining;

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

            // 延迟阶段：先静默等待 decayDelayTicks，期间不消耗本层时长
            if (delayRemaining > 0)
            {
                delayRemaining--;
                return;
            }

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
        /// 健康标签括号内显示当前层剩余时间（如「12时」）。
        /// 显示的是「延迟 + 本层剩余」的总时长，即该层真正会衰减掉的剩余时间。
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (!Props.showRemainingTime) return null;
                int remaining = ticksRemaining + delayRemaining;
                if (remaining < 0) remaining = 0;
                return remaining.ToStringTicksToPeriod(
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
        /// 重置计时器：重新抽取「延迟时长」与「本层时长」。
        /// 延迟为 0 时行为与旧版本完全一致。
        /// </summary>
        private void ResetTimer()
        {
            // 联机兼容：IntRange.RandomInRange 内部是 Rand.RangeInclusive，会破坏联机同步，
            // 改为确定性随机，种子绑定宿主角色（parent.pawn），两端抽到同一组时长。
            Pawn pawn = parent?.pawn;
            delayRemaining = MPSafeRandom.RangeInclusive(
                Props.decayDelayTicks.min, Props.decayDelayTicks.max, pawn, "LevelDecayDelay");
            currentDuration = MPSafeRandom.RangeInclusive(
                Props.ticksPerLevel.min, Props.ticksPerLevel.max, pawn, "LevelDuration");
            ticksRemaining = currentDuration;
        }

        /// <summary>存档/读档：保存计时状态</summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", 0);
            Scribe_Values.Look(ref delayRemaining, "delayRemaining", 0);
            Scribe_Values.Look(ref currentDuration, "currentDuration", 0);
        }
    }
}
