using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 习惯累计组件 —— 让"条件成立"变成"条件满足得够久"
    ///
    /// 工作流程（每 checkIntervalTicks 一次）：
    ///   1. dailyReset=true 且跨天 → 累计清零
    ///   2. 用检测器判断当前是否"在过这种生活"
    ///   3. 满足 → 累计 += 间隔；宽限计时归零
    ///      不满足 → 先消耗宽限；宽限用尽后按 decayMode 处理累计值
    ///   4. 累计值映射到 severity（thresholds 表），通过 severityAdjustment 写回宿主
    ///      → 原版 Hediff.CurStageIndex 按 minSeverity 自动切换 stage
    ///
    /// 为什么把 stage 交给 XML：
    ///   组件不认识 stage，也不认识数值效果；它只维护"一个人过这种生活过了多久"。
    ///   这样加效果 = 在 HediffDef.stages 里加一段，不需要动 C#。
    ///
    /// 性能：
    ///   - 每 60 tick 一次检测（人口几十人的规模可忽略）
    ///   - 检测器实例与上下文对象各缓存一份，热路径无分配
    /// </summary>
    public class QING_HediffComp_HabitAccrual : HediffComp
    {
        /// <summary>强类型配置引用</summary>
        public QING_HediffCompProperties_HabitAccrual Props =>
            (QING_HediffCompProperties_HabitAccrual)props;

        // ═══════════════════════════════════════════════════════════
        // 状态字段（全部进存档）
        // ═══════════════════════════════════════════════════════════

        /// <summary>当前累计 tick</summary>
        private int accruedTicks;

        /// <summary>条件中断后已消耗的宽限 tick</summary>
        private int graceElapsedTicks;

        /// <summary>上次执行每日清零的"游戏日序号"（-1 表示尚未初始化）</summary>
        private int lastResetDay = -1;

        /// <summary>最近一次检测结果（供 tip / 调试读取）</summary>
        private bool lastConditionMet;

        // ═══════════════════════════════════════════════════════════
        // 缓存（不进存档）
        // ═══════════════════════════════════════════════════════════

        private IConditionChecker cachedChecker;
        private bool checkerInitialized;
        private ConditionCheckContext cachedContext;

        // ═══════════════════════════════════════════════════════════
        // 公开只读状态
        // ═══════════════════════════════════════════════════════════

        /// <summary>当前累计 tick 数</summary>
        public int AccruedTicks => accruedTicks;

        /// <summary>上一次检测时条件是否成立</summary>
        public bool ConditionMet => lastConditionMet;

        // ═══════════════════════════════════════════════════════════
        // 生命周期
        // ═══════════════════════════════════════════════════════════

        public override void CompPostMake()
        {
            base.CompPostMake();
            ResetAccrual();
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            // 新挂上时按累计 0 初始化宿主 severity，避免 HediffDef.initialSeverity 让 stage 提前跳档
            if (parent != null)
            {
                parent.Severity = ResolveSeverity(accruedTicks);
            }
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            Pawn pawn = parent?.pawn;
            if (pawn == null || pawn.Dead || pawn.Destroyed) return;

            int interval = Math.Max(1, Props.checkIntervalTicks);
            if (!pawn.IsHashIntervalTick(interval)) return;

            try
            {
                // ── 1. 每日清零 ──────────────────────────────────
                if (Props.dailyReset)
                {
                    int day = GenTicks.TicksGame / GenDate.TicksPerDay;
                    if (lastResetDay < 0)
                    {
                        lastResetDay = day;
                    }
                    else if (day != lastResetDay)
                    {
                        lastResetDay = day;
                        accruedTicks = 0;
                        graceElapsedTicks = 0;
                    }
                }

                // ── 2. 条件检测 ──────────────────────────────────
                bool met = EvaluateCondition(pawn);
                lastConditionMet = met;

                // ── 3. 累计 / 宽限 / 衰减 ────────────────────────
                if (met)
                {
                    accruedTicks += interval;
                    graceElapsedTicks = 0;
                }
                else if (graceElapsedTicks < Props.graceTicks)
                {
                    graceElapsedTicks += interval;
                }
                else
                {
                    switch (Props.decayMode)
                    {
                        case QING_HabitDecayMode.Reset:
                            accruedTicks = 0;
                            break;
                        case QING_HabitDecayMode.Linear:
                            accruedTicks = Math.Max(0, accruedTicks - Math.Max(1, Props.linearDecayPerCheck));
                            break;
                        case QING_HabitDecayMode.Keep:
                        default:
                            break;
                    }
                }

                // ── 4. 累计值 → severity ─────────────────────────
                float target = ResolveSeverity(accruedTicks);
                severityAdjustment += target - parent.Severity;
            }
            catch (Exception ex)
            {
                // 单次异常不能拖垮整个 Hediff 的 tick：记录一次后本组件本次周期跳过
                LogUtil.Warning($"[QING HabitAccrual] Tick 异常 (habit={Props.habitId}): {ex}");
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref accruedTicks, "ha_accruedTicks", 0);
            Scribe_Values.Look(ref graceElapsedTicks, "ha_graceElapsedTicks", 0);
            Scribe_Values.Look(ref lastResetDay, "ha_lastResetDay", -1);
            Scribe_Values.Look(ref lastConditionMet, "ha_lastConditionMet", false);
        }

        // ═══════════════════════════════════════════════════════════
        // 名称括号：累计进度
        // ═══════════════════════════════════════════════════════════

        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (!Props.showProgress) return null;
                if (accruedTicks <= 0) return null;

                int nextThreshold = FindNextThresholdTicks(accruedTicks);
                string current = accruedTicks.ToStringTicksToPeriod(
                    allowSeconds: false, shortForm: true, canUseDecimals: false, allowYears: false, false);

                if (nextThreshold <= 0) return current;

                string next = nextThreshold.ToStringTicksToPeriod(
                    allowSeconds: false, shortForm: true, canUseDecimals: false, allowYears: false, false);

                return $"{current}/{next}";
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 内部实现
        // ═══════════════════════════════════════════════════════════

        private void ResetAccrual()
        {
            accruedTicks = 0;
            graceElapsedTicks = 0;
            lastResetDay = -1;
        }

        /// <summary>把累计 tick 翻译成宿主 severity：取已达到的最后一档</summary>
        private float ResolveSeverity(int ticks)
        {
            float result = Props.habitId == "Homebody" ? 0.001f : 0f;
            List<QING_HabitThreshold> thresholds = Props.thresholds;
            if (thresholds == null) return result;

            for (int i = 0; i < thresholds.Count; i++)
            {
                QING_HabitThreshold threshold = thresholds[i];
                if (threshold == null) continue;
                if (ticks >= threshold.minAccruedTicks)
                {
                    result = threshold.severity;
                }
            }

            return result;
        }

        /// <summary>找下一个尚未达成的阈值，用于显示"当前/下一档"</summary>
        private int FindNextThresholdTicks(int ticks)
        {
            List<QING_HabitThreshold> thresholds = Props.thresholds;
            if (thresholds == null) return 0;

            for (int i = 0; i < thresholds.Count; i++)
            {
                QING_HabitThreshold threshold = thresholds[i];
                if (threshold != null && threshold.minAccruedTicks > ticks)
                {
                    return threshold.minAccruedTicks;
                }
            }

            return 0;
        }

        /// <summary>执行条件检测（检测器缺失时视为条件不成立）</summary>
        private bool EvaluateCondition(Pawn pawn)
        {
            EnsureChecker();
            if (cachedChecker == null) return false;

            if (cachedContext == null)
            {
                cachedContext = new ConditionCheckContext(pawn);
            }
            else
            {
                cachedContext.Pawn = pawn;
                cachedContext.CurrentTick = GenTicks.TicksGame;
                cachedContext.Map = pawn.Map;
            }

            bool met = cachedChecker.Check(cachedContext);
            return Props.invertCondition ? !met : met;
        }

        private void EnsureChecker()
        {
            if (checkerInitialized) return;
            checkerInitialized = true;
            cachedChecker = CreateConfiguredChecker(Props.conditionCheckerId);
        }

        /// <summary>
        /// 创建并配置检测器。
        /// 需要 XML 参数的检测器在这里内建配置；其余交给注册中心（参数不支持，仅取默认实例）。
        /// 新增需要参数的检测器时，在此 switch 里补一个分支即可。
        /// </summary>
        private IConditionChecker CreateConfiguredChecker(string checkerId)
        {
            if (string.IsNullOrEmpty(checkerId)) return null;

            if (PawnBodyPartCheckerFactory.Handles(checkerId))
                return PawnBodyPartCheckerFactory.Create(checkerId, Props.checkerParameters);
            switch (checkerId)
            {
                case "PawnLocation":
                    return CreateLocationChecker();

                case "PawnWeather":
                    return CreateWeatherChecker();

                default:
                    if (ConditionCheckerRegistry.HasChecker(checkerId))
                    {
                        return ConditionCheckerRegistry.GetChecker(checkerId);
                    }
                    LogUtil.Warning($"[QING HabitAccrual] 未找到检测器: {checkerId} (habit={Props.habitId})");
                    return null;
            }
        }

        private PawnLocationChecker CreateLocationChecker()
        {
            PawnLocationChecker checker = new PawnLocationChecker();
            if (Props.checkerParameters == null) return checker;

            for (int i = 0; i < Props.checkerParameters.Count; i++)
            {
                QING_CheckerParameter param = Props.checkerParameters[i];
                if (param == null || string.IsNullOrEmpty(param.key)) continue;

                if (param.key == "requireIndoors" && bool.TryParse(param.value, out bool requireIndoors))
                {
                    checker.Mode = requireIndoors
                        ? PawnLocationChecker.LocationCheckMode.Indoor
                        : PawnLocationChecker.LocationCheckMode.Outdoor;
                }
            }

            return checker;
        }

        private PawnWeatherChecker CreateWeatherChecker()
        {
            PawnWeatherChecker checker = new PawnWeatherChecker();
            if (Props.checkerParameters == null) return checker;

            for (int i = 0; i < Props.checkerParameters.Count; i++)
            {
                QING_CheckerParameter param = Props.checkerParameters[i];
                if (param == null || string.IsNullOrEmpty(param.key)) continue;

                if (param.key == "mode")
                {
                    checker.Mode = param.value switch
                    {
                        "rain" or "raining" => PawnWeatherChecker.WeatherCheckMode.Raining,
                        "clear" => PawnWeatherChecker.WeatherCheckMode.Clear,
                        "specific" => PawnWeatherChecker.WeatherCheckMode.SpecificWeather,
                        _ => PawnWeatherChecker.WeatherCheckMode.Raining
                    };
                }
            }

            return checker;
        }
    }
}
