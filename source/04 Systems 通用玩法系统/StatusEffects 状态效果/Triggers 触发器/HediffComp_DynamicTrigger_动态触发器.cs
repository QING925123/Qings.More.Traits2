using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 动态触发器组件 - 纯粹的动态属性处理器
    ///
    /// 核心职责：
    /// 1. 定期检测触发条件（内置快速检测或桥接ConditionCheckerRegistry）
    /// 2. 管理时间窗口缓冲机制
    /// 3. 计算当前应该返回的Stage索引（供包装器Hediff使用）
    ///
    /// 工作原理：
    /// 本组件不直接重写CurStageIndex（HediffComp无法做到），
    /// 而是通过 QING_HediffWithDynamicTrigger 包装器Hediff类来拦截CurStageIndex调用，
    /// 包装器会调用本组件的 CalculatedStageIndex 属性获取计算结果。
    ///
    /// 时间窗口机制：
    /// - 当条件满足时，设置 effectEndTime = 当前tick + effectDurationTicks
    /// - 在时间窗口内（当前tick < effectEndTime），CalculatedStageIndex 返回 1
    /// - 当时间窗口过期后，CalculatedStageIndex 返回 0
    /// - 这提供了自然的"惯性"效果，避免状态频繁跳变
    ///
    /// 设计原则：
    /// - 纯属性处理器：只负责根据条件动态切换Stage效果
    /// - Hediff的赋予/移除由外部框架统一管理，两者完全解耦
    /// - 无UI显示：作为健康状态存在，不需要Gizmo按钮
    /// - 无自我清理：生命周期由外部框架控制
    ///
    /// 性能设计：
    /// - CalculatedStageIndex 内部只有 O(1) 的整数比较（高频调用安全）
    /// - 条件检测在 CompPostTick 中执行（每60tick一次）
    /// - 无GC分配（高频路径上不创建任何对象）
    /// </summary>
    public partial class QING_HediffComp_DynamicTrigger : HediffComp
    {
        private QING_HediffCompProperties_DynamicTrigger Props =>
            (QING_HediffCompProperties_DynamicTrigger)props;

        // ═══════════════════════════════════════════════════════════
        // 核心状态字段
        // ═══════════════════════════════════════════════════════════

        private int effectEndTime = FAR_PAST_TICK;
        private int lastTriggerTick = FAR_PAST_TICK;
        private bool isOnCooldown = false;
        private bool isActive = true;

        private const int FAR_PAST_TICK = -1000000;
        private const int CHECK_INTERVAL = 60;

        // ═══════════════════════════════════════════════════════════
        // 性能优化：检测器实例缓存
        // 在初始化时一次性创建并配置好检测器，避免每60tick重复new和参数配置
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 缓存的单检测器实例（仅 conditionCheckerId 模式使用）
        /// </summary>
        private IConditionChecker cachedSingleChecker;

        /// <summary>
        /// 缓存的多检测器实例数组（仅 conditionCheckerIds 模式使用）
        /// </summary>
        private IConditionChecker[] cachedMultiCheckers;

        /// <summary>
        /// 检测器是否已初始化
        /// </summary>
        private bool checkersInitialized;
        private bool usesRegistryChecker;
        [ThreadStatic] private static ConditionCheckContext spareContext;

        // ═══════════════════════════════════════════════════════════
        // 多阶段模式状态字段
        // 仅在 multiStageMode=true 时使用
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 多阶段模式下当前检测到的阶段索引
        /// 范围：0 ~ (stageCount-1)
        /// </summary>
        private int currentMultiStageIndex = 0;

        /// <summary>
        /// 多阶段模式下每个阶段的过期时间
        /// 用于时间窗口缓冲，避免频繁跳变
        /// </summary>
        private Dictionary<int, int> stageEndTimes;

        // ═══════════════════════════════════════════════════════════
        // 公开属性
        // ═══════════════════════════════════════════════════════════

        public bool IsActive => isActive && parent?.pawn != null && !parent.pawn.Dead;

        public int CalculatedStageIndex
        {
            get
            {
                if (!isActive) return 0;
                if (isOnCooldown) return 0;

                // 多阶段模式：直接返回当前检测到的阶段索引（带时间窗口缓冲）
                if (Props.multiStageMode)
                {
                    return GetMultiStageIndex();
                }

                // 二阶段模式：原有逻辑
                int currentTick = Find.TickManager.TicksGame;
                bool inTimeWindow = currentTick < effectEndTime;
                bool result = Props.invertCondition ? !inTimeWindow : inTimeWindow;

                return result ? 1 : 0;
            }
        }

        /// <summary>
        /// 获取多阶段模式下的当前阶段索引
        /// 检查当前阶段的时间窗口是否有效，无效则回退到默认阶段(0)
        /// </summary>
        private int GetMultiStageIndex()
        {
            int currentTick = Find.TickManager.TicksGame;

            // 如果当前阶段的时间窗口还有效，返回该阶段
            if (stageEndTimes != null && stageEndTimes.TryGetValue(currentMultiStageIndex, out int endTime) && currentTick < endTime)
            {
                return currentMultiStageIndex;
            }

            // 时间窗口已过期，回退到默认阶段
            return 0;
        }

        // ═══════════════════════════════════════════════════════════
        // 生命周期方法
        // ═══════════════════════════════════════════════════════════

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            using var sample = PerfMonitor.MeasureMountComponent(parent, PerfModule.MountDynamic);
            base.CompPostPostAdd(dinfo);
            try
            {
                ValidateConfiguration();
                PerformInitialCheck();
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING DynamicTrigger] 初始化异常 ({GetDebugLabel()}): {ex}");
            }
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (!isActive) return;

            Pawn pawn = parent?.pawn;
            if (pawn == null || pawn.Dead || pawn.Destroyed) return;

            if (!pawn.IsHashIntervalTick(CHECK_INTERVAL)) return;

            try
            {
                if (!CheckFilterConditions(pawn)) return;

                // 多阶段模式：检测器返回int索引
                if (Props.multiStageMode)
                {
                    stageEndTimes ??= [];
                    int stageIndex = EvaluateConditionAsInt(pawn);

                    // 限制在有效范围内
                    stageIndex = Math.Max(0, Math.Min(stageIndex, Props.stageCount - 1));

                    // 如果阶段发生变化或需要更新时间窗口
                    if (stageIndex != currentMultiStageIndex)
                    {
                        currentMultiStageIndex = stageIndex;
                        int currentTick = Find.TickManager.TicksGame;
                        stageEndTimes[stageIndex] = currentTick + Props.effectDurationTicks;
                    }
                    else
                    {
                        // 同一阶段：延长该阶段的时间窗口
                        int currentTick = Find.TickManager.TicksGame;
                        int newEndTime = currentTick + Props.effectDurationTicks;
                        int existingEndTime = stageEndTimes.TryGetValue(currentMultiStageIndex, out int val) ? val : 0;
                        if (newEndTime > existingEndTime)
                        {
                            stageEndTimes[currentMultiStageIndex] = newEndTime;
                        }
                    }

                    return;
                }

                // 二阶段模式：原有逻辑
                bool conditionMet = EvaluateCondition(pawn);

                if (conditionMet && !isOnCooldown)
                {
                    int currentTick = Find.TickManager.TicksGame;
                    int newEndTime = currentTick + Props.effectDurationTicks;
                    if (newEndTime > effectEndTime)
                    {
                        effectEndTime = newEndTime;
                        lastTriggerTick = currentTick;
                    }
                }

                if (isOnCooldown)
                {
                    int currentTick2 = Find.TickManager.TicksGame;
                    if (currentTick2 >= lastTriggerTick + Props.cooldownTicks)
                    {
                        isOnCooldown = false;
                    }
                }

                if (!conditionMet && effectEndTime < FAR_PAST_TICK + 1 && Props.cooldownTicks > 0)
                {
                    if (!isOnCooldown && Find.TickManager.TicksGame >= effectEndTime)
                    {
                        isOnCooldown = true;
                        lastTriggerTick = Find.TickManager.TicksGame;
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING DynamicTrigger] Tick异常 ({GetDebugLabel()}): {ex}");
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            try
            {
                Scribe_Values.Look(ref effectEndTime, "dt_effectEndTime", FAR_PAST_TICK, false);
                Scribe_Values.Look(ref lastTriggerTick, "dt_lastTriggerTick", FAR_PAST_TICK, false);
                Scribe_Values.Look(ref isOnCooldown, "dt_isOnCooldown", false, false);
                Scribe_Values.Look(ref isActive, "dt_isActive", true, false);

                // 多阶段模式状态
                if (Props.multiStageMode)
                {
                    Scribe_Values.Look(ref currentMultiStageIndex, "dt_currentMultiStageIndex", 0, false);
                    // 新实例首次保存时仍写入空表，保留原存档格式。二阶段模式无需阶段表。
                    if (Scribe.mode == LoadSaveMode.Saving) stageEndTimes ??= [];
                    Scribe_Collections.Look(ref stageEndTimes, "dt_stageEndTimes", LookMode.Value, LookMode.Value);
                    // 旧档缺字段时，原版读取会将引用置空。
                    stageEndTimes ??= [];
                }

                if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    PerformInitialCheck();
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING DynamicTrigger] 序列化异常 ({GetDebugLabel()}): {ex}");
            }
        }
    }
}
