using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 习惯累计的衰减模式
    /// </summary>
    public enum QING_HabitDecayMode
    {
        /// <summary>条件中断且宽限期用尽后，累计值立即清零</summary>
        Reset = 0,

        /// <summary>每次检测按 linearDecayPerCheck 线性扣减</summary>
        Linear = 1,

        /// <summary>不清零也不扣减（累计只增不减，由 dailyReset 负责归零）</summary>
        Keep = 2
    }

    /// <summary>
    /// 单档累计阈值：累计到 minAccruedTicks 后把宿主 Hediff 的 severity 设为 severity
    ///
    /// 为什么用 severity 而不是 stageIndex：
    ///   宿主的 stage 由 HediffDef.stages 的 minSeverity 决定（原版 Hediff.CurStageIndex 每次实时计算），
    ///   组件只负责把"累计时长"翻译成 severity，stage 数、效果内容全部留在 XML，
    ///   这样同一个组件可以服务任意 stage 数量的 Hediff，不必改 C#。
    /// </summary>
    public class QING_HabitThreshold
    {
        /// <summary>达到该累计 tick 数后生效</summary>
        public int minAccruedTicks = 0;

        /// <summary>生效时写入宿主的 severity（对应 HediffDef.stages 的 minSeverity 分段）</summary>
        public float severity = 0.5f;
    }

    /// <summary>
    /// 习惯累计组件配置属性
    ///
    /// 设计意图（对应"软性习惯"这一档机制）：
    ///   - 条件成立时累计 tick，条件中断后先给 graceTicks 宽限，再按衰减模式处理
    ///   - 累计值 → severity → 宿主 stage，原版 stage 机制自动接管数值效果
    ///   - 纯 XML 配置，未来任何"需要待够时间才生效"的 Hediff 都能直接挂
    ///
    /// 与 QING_HediffCompProperties_DynamicTrigger 的分工：
    ///   DynamicTrigger = 条件成立即刻生效 + 时间窗口缓冲（不谈累计）
    ///   HabitAccrual   = 条件成立需要持续足够久才生效（谈累计与宽限）
    ///   两者不要挂在同一个 Hediff 上：包装器 QING_HediffWithDynamicTrigger 会优先采用
    ///   DynamicTrigger 算出的 stage，导致 HabitAccrual 写的 severity 被绕过。
    /// </summary>
    public class QING_HediffCompProperties_HabitAccrual : HediffCompProperties
    {
        /// <summary>习惯标识（存档可读性 / 日志定位用，不参与逻辑）</summary>
        public string habitId = "default";

        /// <summary>条件检测器 ID，如 PawnLocation / PawnWeather；留空则累计只靠 dailyReset 归零</summary>
        public string conditionCheckerId = "";

        /// <summary>检测器参数（复用 QING_CheckerParameter 的 key/value 结构）</summary>
        public List<QING_CheckerParameter> checkerParameters;

        /// <summary>反转检测结果</summary>
        public bool invertCondition = false;

        /// <summary>累计阈值表（按 minAccruedTicks 升序书写，取已达成的最后一档）</summary>
        public List<QING_HabitThreshold> thresholds;

        /// <summary>条件中断后的宽限 tick 数，宽限期内累计值保持不变</summary>
        public int graceTicks = 0;

        /// <summary>宽限期用尽后的衰减模式</summary>
        public QING_HabitDecayMode decayMode = QING_HabitDecayMode.Reset;

        /// <summary>decayMode=Linear 时每次检测扣减的 tick 数</summary>
        public int linearDecayPerCheck = 0;

        /// <summary>是否在每天 0 点把累计清零（"每日累计一次"类习惯用）</summary>
        public bool dailyReset = false;

        /// <summary>检测间隔 tick；调用方需保证是 60 的倍数以避免与其他周期任务错位</summary>
        public int checkIntervalTicks = 60;

        /// <summary>是否在 Hediff 名称后显示累计进度</summary>
        public bool showProgress = true;

        public QING_HediffCompProperties_HabitAccrual()
        {
            compClass = typeof(QING_HediffComp_HabitAccrual);
        }
    }
}
