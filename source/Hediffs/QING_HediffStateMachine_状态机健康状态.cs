using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.Hediffs
{
    /// <summary>
    /// 多阶段状态机Hediff基类
    /// 
    /// 设计目标：
    /// 1. 提供标准化的5状态生命周期管理（Idle/Preparing/Active/Cooldown/Completed）
    /// 2. 内置Tick自动分发系统（根据当前状态调用对应的处理方法）
    /// 3. 支持手动推进Tick（用于尸体等非正常tick场景）
    /// 4. 提供完整的状态持久化支持（存档安全）
    /// 
    /// 适用场景：
    /// - 复活流程（准备→再生→治疗→复活）- 参考ImmortalRegenerant
    /// - 变身过程（蓄力→变身→持续→解除→虚弱）
    /// - 复杂仪式（准备→吟唱→施法→冷却）
    /// - 任何需要多阶段顺序执行的效果
    /// 
    /// 继承关系：
    /// QING_HediffBase (父类)
    ///   └── QING_HediffStateMachine (本类)
    /// 
    /// 状态流转图：
    /// [Idle] ──事件触发──▶ [Preparing] ──条件满足──▶ [Active] ──完成──▶ [Completed]
    ///   │                    │                                      │
    ///   │                    │         超时/中断                     │
    ///   │                    ▼                                      ▼
    ///   │              [Cooldown] ◀───────────────────────────────┘
    ///   │                    │
    ///   ▼                    ▼
    /// （等待下次触发）  回到 [Idle] 或保持 [Completed]
    /// 
    /// 核心特性说明：
    /// 1. Tick分发：重写OnStateXxx_Tick()方法即可，无需管理巨大的if-else
    /// 2. 手动推进：ManualTickAdvance()用于尸体等不正常tick的场景
    /// 3. 状态钩子：OnEnterState/OnExitState在状态切换时自动调用
    /// 4. 安全转换：TransitionTo()防止重复进入同一状态
    /// 
    /// 示例用法（死亡复活）：
    /// public class ResurrectionHediff : QING_HediffStateMachine
    /// {
    ///     private int resurrectionDelay;
    ///     
    ///     protected override void OnEnterState(StateType state)
    ///     {
    ///         if (state == StateType.Preparing)
    ///             resurrectionDelay = Rand.Range(7500, 15000);
    ///     }
    ///     
    ///     protected override void OnStatePreparing_Tick()
    ///     {
    ///         CheckMissingBodyParts();
    ///         if (TicksInCurrentState >= 200)
    ///             TransitionTo(StateType.Active);
    ///     }
    ///     
    ///     protected override void OnStateActive_Tick()
    ///     {
    ///         ContinueHealing();
    ///         if (TicksInCurrentState >= resurrectionDelay && IsReady())
    ///         {
    ///             DoResurrect();
    ///             TransitionTo(StateType.Completed);
    ///         }
    ///     }
    /// }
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
        /// 
        /// 执行流程：
        /// 1. 检查是否重复进入同一状态（如果是则直接返回）
        /// 2. 调用OnExitState(旧状态) - 让子类清理旧状态资源
        /// 3. 更新内部状态变量
        /// 4. 重置tick计数器
        /// 5. 调用OnEnterState(新状态) - 让子类初始化新状态
        /// 6. 刷新Stage缓存（状态变化可能影响属性显示）
        /// 
        /// 注意事项：
        /// - 此方法是状态转换的唯一入口，子类不应直接修改currentState字段
        /// - 钩子方法中抛出异常不会阻止状态转换（已try-catch保护）
        /// - 建议在Active状态的Tick中判断条件满足后调用TransitionTo(StateType.Completed)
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
                Log.Error($"[QING HediffStateMachine] OnExitState异常 ({oldState}->{newState}): {ex}");
            }

            currentState = newState;
            stateTickCounter = 0;

            try
            {
                OnEnterState(newState);
            }
            catch (Exception ex)
            {
                Log.Error($"[QING HediffStateMachine] OnEnterState异常 ({oldState}->{newState}): {ex}");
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
        /// 每tick自动调用（原版Hediff.Tick分发点）
        /// 
        /// 工作原理：
        /// 1. 调用base.Tick()保持原版行为
        /// 2. 安全检查pawn有效性
        /// 3. 递增当前状态计时器
        /// 4. 根据CurrentState分发到对应的OnStateXxx_Tick()方法
        /// 
        /// 性能说明：
        /// - switch语句比if-else链更高效（编译器可优化为跳转表）
        /// - 每个状态方法都是virtual，未重写时为空操作（无开销）
        /// - 只有实际重写的状态方法才会执行代码
        /// </summary>
        public override void Tick()
        {
            base.Tick();

            if (pawn == null) return;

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
        /// 
        /// 使用场景：
        /// - 尸体中的Hediff无法正常接收Tick（参考ImmortalRegenerant的resurrection.TickInterval(250)）
        /// - WorldComponent中批量推进多个实体的状态机
        /// - 测试时快速模拟时间流逝
        /// - 加速/减速效果（传入不同数量的ticks）
        /// 
        /// 实现方式：
        /// 循环调用Tick()方法指定次数
        /// 每次调用都会经过完整的Tick分发流程
        /// 
        /// 性能注意：
        /// 大量ticks（如10000+）可能造成短暂卡顿
        /// 建议单次调用不超过250ticks（约4游戏秒）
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
                    Log.Warning($"[QING HediffMachine] 存档中包含无效状态值{stateInt}，重置为Idle");
                    SetStateDirectly(StateType.Idle, 0);
                }
            }
        }

        #endregion
    }
}
