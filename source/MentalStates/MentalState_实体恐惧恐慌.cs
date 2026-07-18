using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits.MentalStates
{
    /// <summary>
    /// 实体恐惧恐慌精神状态
    /// 当拥有实体恐惧特性的角色附近有异象DLC实体时触发的恐慌状态
    ///
    /// 设计说明：
    /// - 仿照 MentalState_AnimalFearPanic 的结构
    /// - 使用 GenRadial.RadialDistinctThingsAround 进行高效范围查询
    /// - 通过 RaceProps.IsAnomalyEntity 判断目标是否为异象实体
    /// - 需要Anomaly DLC激活才能正常工作
    /// </summary>
    public class MentalState_EntityFearPanic : MentalState
    {
        /// <summary>
        /// 上次看到实体的游戏tick（-1 表示从未看到或已重置）
        /// 用于判断何时可以恢复正常状态
        /// </summary>
        private int lastEntitySeenTick = -1;

        /// <summary>
        /// 不能提前结束
        /// 必须等到实体离开范围足够长时间后才能恢复
        /// </summary>
        protected override bool CanEndBeforeMaxDurationNow
        {
            get
            {
                return false;
            }
        }

        /// <summary>
        /// 社交模式关闭
        /// 恐慌状态下无法进行社交互动
        /// </summary>
        public override RandomSocialMode SocialModeMax()
        {
            return RandomSocialMode.Off;
        }

        /// <summary>
        /// 每200帧检查一次实体存在状态
        /// </summary>
        public override void MentalStateTick(int delta)
        {
            base.MentalStateTick(delta);

            // 每200帧检查一次（约3.3秒，平衡性能与响应速度）
            if (this.pawn.IsHashIntervalTick(200, delta))
            {
                // 检查附近是否有异象实体
                bool hasEntity = this.lastEntitySeenTick < 0 || NearAnomalyEntity(this.pawn);

                if (hasEntity)
                {
                    // 有异象实体在附近，重置恢复计时器
                    this.lastEntitySeenTick = Find.TickManager.TicksGame;
                }

                // 检查是否满足恢复条件：实体已离开且超过最小恢复时间
                bool canRecover = this.lastEntitySeenTick >= 0
                    && Find.TickManager.TicksGame >= this.lastEntitySeenTick + this.def.minTicksBeforeRecovery;

                if (canRecover)
                {
                    // 恢复正常状态
                    base.RecoverFromState();
                }
            }
        }

        /// <summary>
        /// 数据持久化
        /// 保存/加载 lastEntitySeenTick 字段
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<int>(ref this.lastEntitySeenTick, "lastEntitySeenTick", -1, false);
        }

        /// <summary>
        /// 检查附近是否有异象DLC实体
        ///
        /// 检测逻辑：
        /// - 使用 GenRadial.RadialDistinctThingsAround 高效查询10格范围内的所有Pawn
        /// - 过滤条件：RaceProps.IsAnomalyEntity == true（需要Anomaly DLC）
        /// - 包含金属怪形、蹒跚者、嵌合兽等所有异象实体
        /// </summary>
        /// <param name="pawn">待检查的角色</param>
        /// <returns>附近是否有异象实体</param>
        private bool NearAnomalyEntity(Pawn pawn)
        {
            // 前置检查：必须已生成到地图上
            if (!pawn.SpawnedOrAnyParentSpawned)
            {
                return false;
            }

            // 前置检查：Anomaly DLC必须激活
            if (!QING_Traits.Utilities.ModDetectionUtility.IsAnomalyActive)
            {
                return false;
            }

            // 检查10格范围内的所有生物
            foreach (Pawn otherPawn in GenRadial.RadialDistinctThingsAround(
                pawn.PositionHeld,
                pawn.MapHeld,
                10f,
                true).OfType<Pawn>().Distinct<Pawn>())
            {
                // 检查是否是异象DLC实体
                // IsAnomalyEntity 是 RimWorld Anomaly DLC 新增的属性
                // 标识该种族属于异象实体（如金属怪形、蹒跚者等）
                if (otherPawn.RaceProps.IsAnomalyEntity)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// 实体恐惧恐慌精神状态工作器
    /// 用于判断精神状态是否可以触发
    ///
    /// 触发条件：
    /// 1. 角色已生成到地图上
    /// 2. 角色拥有 QING_STKJ（实体恐惧）特性
    /// 3. 附近有异象DLC实体
    /// </summary>
    public class MentalStateWorker_EntityFearPanic : MentalStateWorker
    {
        /// <summary>
        /// 检查精神状态是否可以发生
        /// </summary>
        public override bool StateCanOccur(Pawn pawn)
        {
            // 检查基本条件
            if (!pawn.Spawned)
            {
                return false;
            }

            // 检查是否拥有实体恐惧特性（使用缓存系统优化性能）
            if (!QING_TraitCache.HasTrait(pawn, "QING_STKJ"))
            {
                return false;
            }

            // 敌对角色有90%概率被阻止进入恐慌状态（避免战斗中频繁崩溃）
            if (pawn.HostileTo(Faction.OfPlayer) && MPSafeRandom.Chance(0.9f, pawn, "EntityPanicBlock"))
            {
                return false;
            }

            // 检查基本触发条件 + 附近是否有异象实体
            return base.StateCanOccur(pawn) && NearAnomalyEntity(pawn);
        }

        /// <summary>
        /// 检查附近是否有异象DLC实体
        /// 与 MentalState_EntityFearPanic.NearAnomalyEntity 保持一致的检测逻辑
        /// </summary>
        /// <param name="pawn">待检查的角色</param>
        /// <returns>附近是否有异象实体</returns>
        private bool NearAnomalyEntity(Pawn pawn)
        {
            // 前置检查：必须已生成到地图上
            if (!pawn.SpawnedOrAnyParentSpawned)
            {
                return false;
            }

            // 前置检查：Anomaly DLC必须激活
            if (!QING_Traits.Utilities.ModDetectionUtility.IsAnomalyActive)
            {
                return false;
            }

            // 检查10格范围内的所有生物
            foreach (Pawn otherPawn in GenRadial.RadialDistinctThingsAround(
                pawn.PositionHeld,
                pawn.MapHeld,
                10f,
                true).OfType<Pawn>().Distinct<Pawn>())
            {
                // 检查是否是异象DLC实体
                if (otherPawn.RaceProps.IsAnomalyEntity)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
