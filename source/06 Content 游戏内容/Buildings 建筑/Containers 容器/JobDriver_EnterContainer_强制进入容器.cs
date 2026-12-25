using System;
using System.Collections.Generic;
using Verse;
using Verse.AI;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 强制进入容器建筑的 JobDriver 模板 — QING_Traits v3.0 框架新增
    /// 
    /// 设计目标：
    /// 1. 统一"Pawn走到建筑→执行进入动画→消失在建筑内"的标准流程
    /// 2. 封装安全的 DeSpawn → TryAdd → 回滚 机制
    /// 3. 自动触发建筑的处理逻辑（TryStartProcessing）
    /// 4. 提供丰富的子类扩展点用于自定义行为
    /// </summary>
    public abstract class JobDriver_EnterContainer<TBuilding> : JobDriver where TBuilding : Building, IThingHolder
    {
        #region 常量与属性

        private const TargetIndex BuildingInd = TargetIndex.A;

        protected TBuilding ContainerBuilding => (TBuilding)job.GetTarget(BuildingInd).Thing;

        #endregion

        #region 子类扩展点

        /// <summary>
        /// 【可选重写】进入前的最终检查
        /// 返回 false 则取消整个 Job（不会进入建筑）
        /// 用于复杂的条件判断（如Pawn状态、建筑状态等）
        /// </summary>
        protected virtual bool CanEnter(Pawn pawn, TBuilding building) => true;

        /// <summary>
        /// 【可选重写】进入动画/等待时间（Tick数）
        /// 默认值：60 Tick（约1秒实时时间）
        /// 常用参考：
        ///   - 60 = 快速进入（1秒）
        ///   - 120 = 标准进入（2秒）
        ///   - 240 = 慢速进入（4秒，用于复杂设备）
        /// </summary>
        protected virtual int GetEnterDuration() => 60;

        /// <summary>
        /// 【可选重写】进入成功后的回调钩子
        /// 在 Pawn 成功装入容器且建筑开始处理后调用
        /// 可用于播放特殊音效、发送消息、修改状态等
        /// </summary>
        protected virtual void OnEnterSuccess(Pawn pawn, TBuilding building) { }

        /// <summary>
        /// 【可选重写】进入失败时的回调钩子
        /// 在任何导致进入失败的场景中调用
        /// </summary>
        protected virtual void OnEnterFailed(Pawn pawn, TBuilding building, string reason) { }

        #endregion

        #region Job 预约

        /// <summary>
        /// 预约目标建筑
        /// </summary>
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(ContainerBuilding, job, 1, -1, null, errorOnFailed);
        }

        #endregion

        #region Toil 流程定义

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(BuildingInd);

            this.FailOn(() =>
            {
                var building = ContainerBuilding;
                if (building is Building_ContainerBase<Thing> container)
                {
                    return container.IsWorking || container.HasSubject();
                }
                return false;
            });

            // 容器建筑已移除 def 级"操作点"，改用 Touch：走到任意相邻格即可进入
            yield return Toils_Goto.GotoThing(BuildingInd, PathEndMode.Touch);

            Toil enter = Toils_General.Wait(GetEnterDuration());
            enter.WithProgressBarToilDelay(BuildingInd);

            TBuilding targetBuilding = ContainerBuilding;
            Map map = pawn.Map;

            enter.initAction = delegate
            {
                if (targetBuilding == null || targetBuilding.Destroyed)
                {
                    EndJobWith(JobCondition.Incompletable);
                    OnEnterFailed(pawn, targetBuilding, "QING_EnterFail_BuildingDestroyed".Translate());
                    return;
                }

                if (!CanEnter(pawn, targetBuilding))
                {
                    EndJobWith(JobCondition.Incompletable);
                    OnEnterFailed(pawn, targetBuilding, "QING_EnterFail_ConditionNotMet".Translate());
                    return;
                }

                if (targetBuilding is Building_ContainerBase<Thing> container && (container.IsWorking || container.HasSubject()))
                {
                    EndJobWith(JobCondition.Incompletable);
                    OnEnterFailed(pawn, targetBuilding, "QING_EnterFail_IsWorkingOrOccupied".Translate());
                    return;
                }

                pawn.DeSpawn();

                bool success = false;
                if (targetBuilding is Building_ContainerBase<Thing> baseContainer)
                {
                    success = baseContainer.TryAcceptSubject(pawn);
                }
                else if (targetBuilding is IThingHolder holder)
                {
                    var thingOwner = holder.GetDirectlyHeldThings();
                    success = thingOwner.TryAdd(pawn);
                }

                if (success)
                {
                    if (targetBuilding is Building_ContainerBase<Thing> startableContainer)
                    {
                        startableContainer.TryStartProcessing();
                    }

                    OnEnterSuccess(pawn, targetBuilding);
                }
                else
                {
                    // 注意：容器建筑已移除操作点，InteractionCell 会是 IntVec3.Invalid，
                    // 回滚落点改用建筑自身所在格
                    GenSpawn.Spawn(pawn, targetBuilding.Position, map);
                    LogUtil.Error($"[QING] JobDriver_EnterContainer: 强制进入失败，已回滚 Pawn: {pawn.NameShortColored}");
                    EndJobWith(JobCondition.Incompletable);
                    OnEnterFailed(pawn, targetBuilding, "QING_EnterFail_ContainerRejected".Translate());
                }
            };

            yield return enter;
        }

        #endregion
    }
}
