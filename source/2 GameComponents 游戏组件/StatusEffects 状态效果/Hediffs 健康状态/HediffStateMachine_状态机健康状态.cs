using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.Hediffs
{
    /// <summary>
    /// 多阶段状态机Hediff基类
    /// 继承关系：
    /// QING_HediffBase (父类)
    ///   └── QING_HediffStateMachine (本类)
    /// </summary>
    public abstract class QING_HediffStateMachine : QING_HediffBase
    {
        #region 状态定义

        public enum StateType
        {
            Idle = 0,
            Preparing = 1,
            Active = 2,
            Cooldown = 3,
            Completed = 4
        }

        private StateType currentState = StateType.Idle;
        private int stateTickCounter = 0;

        #endregion

        #region 属性访问

        public StateType CurrentState => currentState;
        public int TicksInCurrentState => stateTickCounter;

        public virtual string StateLabel
        {
            get
            {
                return $"QING_State_{currentState}".Translate();
            }
        }

        public bool IsIdle => currentState == StateType.Idle;
        public bool IsPreparing => currentState == StateType.Preparing;
        public bool IsActive => currentState == StateType.Active;
        public bool IsInCooldown => currentState == StateType.Cooldown;
        public bool IsCompleted => currentState == StateType.Completed;

        #endregion

        #region 状态转换控制

        /// <summary>
        /// 转换到新状态（带安全检查和钩子调用）
        /// </summary>
        protected void TransitionTo(StateType newState)
        {
            if (currentState == newState) return;

            StateType oldState = currentState;

            try
            {
                OnExitState(oldState);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING HediffStateMachine] OnExitState异常 ({oldState}->{newState}): {ex}");
            }

            currentState = newState;
            stateTickCounter = 0;

            try
            {
                OnEnterState(newState);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING HediffStateMachine] OnEnterState异常 ({oldState}->{newState}): {ex}");
            }

            InvalidateStageCache();
        }

        /// <summary>
        /// 强制设置状态（跳过钩子，仅用于序列化恢复等特殊情况）
        /// 一般情况下应使用TransitionTo()以保持钩子逻辑完整性
        /// </summary>
        internal void SetStateDirectly(StateType state, int ticks)
        {
            currentState = state;
            stateTickCounter = ticks;
        }

        #endregion

        #region Tick处理系统

        /// <summary>
        /// 状态机Tick间隔（默认60tick=1秒）
        ///
        /// 设计意图：
        /// - 提供内置的性能保护机制
        /// - 子类可通过重写此属性自定义间隔
        /// - 防止未来子类忘记添加间隔控制导致的性能回归
        ///
        /// 推荐值：
        /// - 60 (1秒): 适用于大多数状态机逻辑
        /// - 250 (~4秒): 适用于低频检测
        /// - 1: 完全禁用保护（仅用于特殊需求）
        /// </summary>
        protected virtual int StateMachineTickInterval => 60;

        /// <summary>
        /// 每tick自动调用（原版Hediff.Tick分发点）
        ///
        /// 性能优化：添加内部计时器保护
        /// - 使用pawn.IsHashIntervalTick进行高效间隔控制
        /// - 避免每tick都执行完整的状态机逻辑
        /// - 为未来子类提供默认的性能安全保障
        /// </summary>
        public override void Tick()
        {
            base.Tick();

            if (pawn == null) return;

            // ✅ 性能优化：内部计时器保护（防止高频调用）
            // 使用IsHashIntervalTick而非手动计数器，利用原版优化的哈希间隔算法
            if (!pawn.IsHashIntervalTick(StateMachineTickInterval)) return;

            stateTickCounter++;

            switch (currentState)
            {
                case StateType.Idle:
                    OnStateIdle_Tick();
                    break;

                case StateType.Preparing:
                    OnStatePreparing_Tick();
                    break;

                case StateType.Active:
                    OnStateActive_Tick();
                    break;

                case StateType.Cooldown:
                    OnStateCooldown_Tick();
                    break;

                case StateType.Completed:
                    OnStateCompleted_Tick();
                    break;
            }
        }

        /// <summary>
        /// 手动推进指定数量的Tick
        /// </summary>
        public void ManualTickAdvance(int ticks)
        {
            if (ticks <= 0) return;

            for (int i = 0; i < ticks; i++)
            {
                Tick();
            }
        }

        #endregion

        #region 状态钩子（子类按需重写）

        #region 进入/退出钩子

        protected virtual void OnEnterState(StateType state)
        {
        }

        protected virtual void OnExitState(StateType state)
        {
        }

        #endregion

        #region 各状态Tick处理

        protected virtual void OnStateIdle_Tick()
        {
        }

        protected virtual void OnStatePreparing_Tick()
        {
        }

        protected virtual void OnStateActive_Tick()
        {
        }

        protected virtual void OnStateCooldown_Tick()
        {
        }

        protected virtual void OnStateCompleted_Tick()
        {
        }

        #endregion

        #endregion

        #region 辅助方法

        protected void ResetToIdle()
        {
            TransitionTo(StateType.Idle);
        }

        protected void CompleteProcess()
        {
            TransitionTo(StateType.Completed);
        }

        #endregion

        #region 序列化

        public override void ExposeData()
        {
            base.ExposeData();

            int stateInt = (int)currentState;
            Scribe_Values.Look(ref stateInt, "qingSM_state", 0);
            Scribe_Values.Look(ref stateTickCounter, "qingSM_ticks", 0);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (stateInt >= 0 && stateInt <= 4)
                {
                    SetStateDirectly((StateType)stateInt, stateTickCounter);
                }
                else
                {
                    LogUtil.Warning($"[QING HediffMachine] 存档中包含无效状态值{stateInt}，重置为Idle");
                    SetStateDirectly(StateType.Idle, 0);
                }
            }
        }

        #endregion
    }
}
