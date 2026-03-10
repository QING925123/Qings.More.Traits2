using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits.MentalStates
{
    /// <summary>
    /// 动物恐惧恐慌精神状态
    /// 当拥有动物恐惧特性的角色附近有野生动物时触发的恐慌状态
    /// </summary>
    public class MentalState_AnimalFearPanic : MentalState
    {
        private int lastAnimalSeenTick = -1;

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
                // 检查附近是否有野生动物
                bool hasAnimal = this.lastAnimalSeenTick < 0 || NearWildAnimal(this.pawn);

                if (hasAnimal)
                {
                    // 有野生动物，重置计时器
                    this.lastAnimalSeenTick = Find.TickManager.TicksGame;
                }

                // 检查是否可以恢复
                bool canRecover = this.lastAnimalSeenTick >= 0 && Find.TickManager.TicksGame >= this.lastAnimalSeenTick + this.def.minTicksBeforeRecovery;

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
            Scribe_Values.Look<int>(ref this.lastAnimalSeenTick, "lastAnimalSeenTick", -1, false);
        }

        /// <summary>
        /// 检查附近是否有野生动物
        /// </summary>
        private bool NearWildAnimal(Pawn pawn)
        {
            if (!pawn.SpawnedOrAnyParentSpawned)
            {
                return false;
            }

            // 检查10格范围内的所有生物
            foreach (Pawn otherPawn in GenRadial.RadialDistinctThingsAround(pawn.PositionHeld, pawn.MapHeld, 10f, true).OfType<Pawn>().Distinct<Pawn>())
            {
                // 检查是否是野生动物
                if (otherPawn.RaceProps.Animal && (otherPawn.Faction == null || otherPawn.InAggroMentalState))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// 动物恐惧恐慌精神状态工作器
    /// 用于判断精神状态是否可以触发
    /// </summary>
    public class MentalStateWorker_AnimalFearPanic : MentalStateWorker
    {
        /// <summary>
        /// 检查精神状态是否可以发生
        /// </summary>
        public override bool StateCanOccur(Pawn pawn)
        {
            // 检查基本条件
            if (!pawn.Spawned || pawn.story == null || !pawn.story.traits.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_DWKJ", false)))
            {
                return false;
            }

            // 敌人只有10%概率触发恐惧（90%概率被阻止）
            if (pawn.HostileTo(Faction.OfPlayer) && Rand.Chance(0.9f))
            {
                return false;
            }

            // 检查附近是否有野生动物
            return base.StateCanOccur(pawn) && NearWildAnimal(pawn);
        }

        /// <summary>
        /// 检查附近是否有野生动物
        /// </summary>
        private bool NearWildAnimal(Pawn pawn)
        {
            if (!pawn.SpawnedOrAnyParentSpawned)
            {
                return false;
            }

            // 检查10格范围内的所有生物
            foreach (Pawn otherPawn in GenRadial.RadialDistinctThingsAround(pawn.PositionHeld, pawn.MapHeld, 10f, true).OfType<Pawn>().Distinct<Pawn>())
            {
                // 检查是否是野生动物
                if (otherPawn.RaceProps.Animal && (otherPawn.Faction == null || otherPawn.InAggroMentalState))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
