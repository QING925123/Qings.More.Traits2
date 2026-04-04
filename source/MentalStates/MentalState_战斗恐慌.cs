using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits.MentalStates
{
    /// <summary>
    /// 战斗惊慌崩溃精神状态
    /// 当拥有温和特性的角色参与战斗时触发的惊慌崩溃状态
    /// </summary>
    public class MentalState_CombatPanic : MentalState
    {
        private int lastCombatTick = -1;

        /// <summary>
        /// 不能提前结束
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
        /// </summary>
        public override RandomSocialMode SocialModeMax()
        {
            return RandomSocialMode.Off;
        }

        /// <summary>
        /// 每200帧检查一次
        /// </summary>
        public override void MentalStateTick(int delta)
        {
            base.MentalStateTick(delta);

            // 每200帧检查一次
            if (this.pawn.IsHashIntervalTick(200, delta))
            {
                // 检查是否仍在战斗中
                bool inCombat = this.lastCombatTick < 0 || InCombat(this.pawn);

                if (inCombat)
                {
                    // 仍在战斗中，重置计时器
                    this.lastCombatTick = Find.TickManager.TicksGame;
                }

                // 检查是否可以恢复
                bool canRecover = this.lastCombatTick >= 0 && Find.TickManager.TicksGame >= this.lastCombatTick + this.def.minTicksBeforeRecovery;

                if (canRecover)
                {
                    // 恢复正常状态
                    base.RecoverFromState();
                }
            }
        }

        /// <summary>
        /// 数据持久化
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look<int>(ref this.lastCombatTick, "lastCombatTick", -1, false);
        }

        /// <summary>
        /// 检查角色是否在战斗中
        /// </summary>
        private bool InCombat(Pawn pawn)
        {
            if (!pawn.SpawnedOrAnyParentSpawned)
            {
                return false;
            }

            // 检查是否正在攻击
            if (pawn.CurJob != null && (pawn.CurJob.def == JobDefOf.AttackMelee || pawn.CurJob.def == JobDefOf.AttackStatic))
            {
                return true;
            }

            // 检查附近是否有敌人
            foreach (Pawn otherPawn in GenRadial.RadialDistinctThingsAround(pawn.PositionHeld, pawn.MapHeld, 15f, true).OfType<Pawn>().Distinct<Pawn>())
            {
                if (otherPawn.HostileTo(pawn) && otherPawn.Spawned && !otherPawn.Downed && !otherPawn.Dead)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// 战斗惊慌崩溃精神状态工作器
    /// 用于判断精神状态是否可以触发
    /// </summary>
    public class MentalStateWorker_CombatPanic : MentalStateWorker
    {
        /// <summary>
        /// 检查精神状态是否可以发生
        /// </summary>
        public override bool StateCanOccur(Pawn pawn)
        {
            // 检查基本条件
            if (!pawn.Spawned || pawn.story == null || !pawn.story.traits.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_CSYJ", false)))
            {
                return false;
            }

            // 敌人只有10%概率触发恐慌（90%概率被阻止）
            if (pawn.HostileTo(Faction.OfPlayer) && Rand.Chance(0.9f))
            {
                return false;
            }

            // 检查是否在战斗中
            return base.StateCanOccur(pawn) && InCombat(pawn);
        }

        /// <summary>
        /// 检查角色是否在战斗中
        /// </summary>
        private bool InCombat(Pawn pawn)
        {
            if (!pawn.SpawnedOrAnyParentSpawned)
            {
                return false;
            }

            // 检查是否正在攻击
            if (pawn.CurJob != null && (pawn.CurJob.def == JobDefOf.AttackMelee || pawn.CurJob.def == JobDefOf.AttackStatic))
            {
                return true;
            }

            // 检查附近是否有敌人
            foreach (Pawn otherPawn in GenRadial.RadialDistinctThingsAround(pawn.PositionHeld, pawn.MapHeld, 15f, true).OfType<Pawn>().Distinct<Pawn>())
            {
                if (otherPawn.HostileTo(pawn) && otherPawn.Spawned && !otherPawn.Downed && !otherPawn.Dead)
                {
                    return true;
                }
            }

            return false;
        }
    }
}