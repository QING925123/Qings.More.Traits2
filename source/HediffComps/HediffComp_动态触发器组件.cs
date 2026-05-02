using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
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
    public class QING_HediffComp_DynamicTrigger : HediffComp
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
        // 公开属性
        // ═══════════════════════════════════════════════════════════

        public bool IsActive => isActive && parent?.pawn != null && !parent.pawn.Dead;

        public int CalculatedStageIndex
        {
            get
            {
                if (!isActive) return 0;
                if (isOnCooldown) return 0;

                int currentTick = Find.TickManager.TicksGame;
                bool inTimeWindow = currentTick < effectEndTime;
                bool result = Props.invertCondition ? !inTimeWindow : inTimeWindow;

                return result ? 1 : 0;
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 生命周期方法
        // ═══════════════════════════════════════════════════════════

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            try
            {
                ValidateConfiguration();
                PerformInitialCheck();
            }
            catch (Exception ex)
            {
                Log.Error($"[QING DynamicTrigger] 初始化异常 ({GetDebugLabel()}): {ex.Message}");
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
                Log.Error($"[QING DynamicTrigger] Tick异常 ({GetDebugLabel()}): {ex.Message}");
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

                if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    PerformInitialCheck();
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[QING DynamicTrigger] 序列化异常 ({GetDebugLabel()}): {ex.Message}");
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 核心条件检测引擎
        // ═══════════════════════════════════════════════════════════

        private bool EvaluateCondition(Pawn pawn)
        {
            bool result;

            switch (Props.triggerType)
            {
                case QING_DynamicTriggerType.None:
                    result = false;
                    break;

                case QING_DynamicTriggerType.PlayerForced:
                    result = EvaluatePlayerForced(pawn);
                    break;

                case QING_DynamicTriggerType.NotPlayerForced:
                    result = !EvaluatePlayerForced(pawn);
                    break;

                case QING_DynamicTriggerType.HasJob:
                    result = pawn.CurJob != null;
                    break;

                case QING_DynamicTriggerType.NoJob:
                    result = pawn.CurJob == null;
                    break;

                case QING_DynamicTriggerType.Drafted:
                    result = pawn.Drafted;
                    break;

                case QING_DynamicTriggerType.NotDrafted:
                    result = !pawn.Drafted;
                    break;

                case QING_DynamicTriggerType.ConditionChecker:
                    result = EvaluateConditionChecker(pawn);
                    break;

                default:
                    Log.Warning($"[QING DynamicTrigger] 未知的触发类型: {Props.triggerType}");
                    result = false;
                    break;
            }

            return result;
        }

        private bool EvaluatePlayerForced(Pawn pawn)
        {
            if (pawn.CurJob == null) return false;
            return pawn.CurJob.playerForced && !pawn.Drafted;
        }

        private bool EvaluateConditionChecker(Pawn pawn)
        {
            if (Props.conditionCheckerIds != null && Props.conditionCheckerIds.Count > 0)
            {
                return EvaluateMultipleCheckers(pawn);
            }

            if (!string.IsNullOrEmpty(Props.conditionCheckerId))
            {
                return EvaluateSingleChecker(pawn, Props.conditionCheckerId);
            }

            Log.Warning($"[QING DynamicTrigger] triggerType=ConditionChecker 但未指定检测器ID ({GetDebugLabel()})");
            return false;
        }

        private bool EvaluateSingleChecker(Pawn pawn, string checkerId)
        {
            if (!ConditionCheckerRegistry.HasChecker(checkerId))
            {
                Log.Warning($"[QING DynamicTrigger] 未找到检测器: {checkerId}");
                return false;
            }

            var context = CreateCheckerContext(pawn);
            return ConditionCheckerRegistry.Check(checkerId, context);
        }

        private bool EvaluateMultipleCheckers(Pawn pawn)
        {
            var context = CreateCheckerContext(pawn);

            if (Props.conditionLogic == QING_ConditionLogic.Or)
            {
                foreach (var checkerId in Props.conditionCheckerIds)
                {
                    if (ConditionCheckerRegistry.HasChecker(checkerId))
                    {
                        if (ConditionCheckerRegistry.Check(checkerId, context))
                        {
                            return true;
                        }
                    }
                }
                return false;
            }
            else
            {
                foreach (var checkerId in Props.conditionCheckerIds)
                {
                    if (!ConditionCheckerRegistry.HasChecker(checkerId))
                    {
                        Log.Warning($"[QING DynamicTrigger] 未找到检测器: {checkerId}");
                        return false;
                    }

                    if (!ConditionCheckerRegistry.Check(checkerId, context))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        private ConditionCheckContext CreateCheckerContext(Pawn pawn)
        {
            var context = new ConditionCheckContext(pawn);

            if (Props.checkerParameters != null && Props.checkerParameters.Count > 0)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param != null && !string.IsNullOrEmpty(param.key))
                    {
                        context.SetExtraData(param.key, param.value);
                    }
                }
            }

            return context;
        }

        // ═══════════════════════════════════════════════════════════
        // 过滤条件检查
        // ═══════════════════════════════════════════════════════════

        private bool CheckFilterConditions(Pawn pawn)
        {
            if (Props.requireDrafted && !pawn.Drafted) return false;
            if (Props.requireNotDrafted && pawn.Drafted) return false;
            return true;
        }

        // ═══════════════════════════════════════════════════════════
        // 配置验证和初始化
        // ═══════════════════════════════════════════════════════════

        private void ValidateConfiguration()
        {
            if (Props.triggerType == QING_DynamicTriggerType.None)
            {
                Log.Warning($"[QING DynamicTrigger] triggerType为None，组件将不会触发任何效果 ({GetDebugLabel()})");
            }

            if (Props.effectDurationTicks < 0)
            {
                Log.Warning($"[QING DynamicTrigger] effectDurationTicks不能为负数，已重置为0 ({GetDebugLabel()})");
                Props.effectDurationTicks = 0;
            }
        }

        private void PerformInitialCheck()
        {
            Pawn pawn = parent?.pawn;
            if (pawn == null || pawn.Dead || pawn.Destroyed)
            {
                isActive = false;
            }
        }

        private string GetDebugLabel()
        {
            return parent?.def?.defName ?? "Unknown";
        }
    }
}
