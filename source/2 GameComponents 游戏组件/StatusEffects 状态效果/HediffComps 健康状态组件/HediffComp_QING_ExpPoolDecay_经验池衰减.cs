using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 经验池衰减 —— 组件
    ///
    /// 【功能】
    /// 让 <see cref="Hediff_QING_ExpPool"/> 里的经验随时间流失：
    /// 每 <see cref="HediffCompProperties_QING_ExpPoolDecay.decayIntervalTicks"/> tick
    /// 扣掉一次 <see cref="Hediff_QING_ExpPool.ComputeDecayPerInterval"/> 算出的量。
    ///
    /// 【为什么用 CompPostTickInterval 而不是 CompPostTick】
    /// 原版 <c>HediffWithComps.PostTickInterval(int delta)</c> 会把 delta 直接转发给
    /// 每个 comp 的 <c>CompPostTickInterval(ref severityAdjustment, int delta)</c>，
    /// 而 <c>Hediff.TickInterval</c> 本身是被批量调度的（delta 常常 > 1）。
    /// 用累加器吸收 delta，无论调度批次如何变化，衰减节奏都精确到 tick。
    ///
    /// 【为什么只有 10 级以后才衰减】
    /// 与 1.7 <c>SkillRecord.Interval</c> 完全一致：0~9 级永不遗忘。
    /// 池子也遵守这条，避免"新手刚攒点经验就蒸发"的挫败感。
    /// </summary>
    public class HediffComp_QING_ExpPoolDecay : HediffComp
    {
        /// <summary>强类型配置引用</summary>
        public HediffCompProperties_QING_ExpPoolDecay Props => (HediffCompProperties_QING_ExpPoolDecay)props;

        /// <summary>距上次衰减累积的 tick</summary>
        private int ticksAccum;

        /// <summary>最近一次衰减的每间隔流失量（UI 显示用；0 表示当前不流失）</summary>
        private float lastDecayPerInterval;

        /// <summary>最近一次衰减的每间隔流失量，供窗口读取</summary>
        public float LastDecayPerInterval => lastDecayPerInterval;

        /// <summary>
        /// 定时衰减：累积 delta，攒够一个间隔就扣一次（支持一次调度跨越多个间隔）。
        /// </summary>
        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            base.CompPostTickInterval(ref severityAdjustment, delta);

            if (parent is not Hediff_QING_ExpPool pool) return;
            Pawn holder = pool.pawn;
            if (holder == null) return;

            int interval = Props.decayIntervalTicks;
            if (interval <= 0) interval = 200;

            ticksAccum += delta;
            if (ticksAccum < interval) return;

            int steps = ticksAccum / interval;
            ticksAccum -= steps * interval;

            // 池子已经空了就不必再算，光是算也要遍历一次等级曲线
            if (pool.poolXp <= 0f)
            {
                lastDecayPerInterval = 0f;
                return;
            }

            float perStep = Hediff_QING_ExpPool.ComputeDecayPerInterval(holder, pool.DecayReferenceLevel);
            lastDecayPerInterval = perStep;
            if (perStep <= 0f) return;

            float loss = perStep * steps;
            pool.poolXp = Mathf.Max(0f, pool.poolXp - loss);
        }

        /// <summary>存档：累加器与显示值都要留，避免读档后节奏抖动</summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref ticksAccum, "expPoolTicksAccum", 0);
            Scribe_Values.Look(ref lastDecayPerInterval, "expPoolLastDecay", 0f);
        }
    }
}
