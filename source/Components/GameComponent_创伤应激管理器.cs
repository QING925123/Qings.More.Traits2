using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits.Components
{
    /// <summary>
    /// 创伤应激特性管理器
    /// 基于原版特性拓展懦夫的战斗判定机制，实现战斗时的惊慌崩溃效果
    /// </summary>
    public class GameComponent_CSYJManager : GameComponent
    {
        /// <summary>
        /// 拥有创伤应激特性的角色集合
        /// </summary>
        private HashSet<Pawn> csyjPawns = new HashSet<Pawn>();

        /// <summary>
        /// 构造函数
        /// </summary>
        public GameComponent_CSYJManager()
        {
        }

        /// <summary>
        /// 构造函数
        /// </summary>
        public GameComponent_CSYJManager(Game game)
        {
        }

        /// <summary>
        /// 初始化
        /// </summary>
        private void Initialize()
        {
            if (csyjPawns == null)
            {
                csyjPawns = new HashSet<Pawn>();
            }
        }

        /// <summary>
        /// 开始新游戏时调用
        /// </summary>
        public override void StartedNewGame()
        {
            Initialize();
            base.StartedNewGame();
        }

        /// <summary>
        /// 加载游戏时调用
        /// </summary>
        public override void LoadedGame()
        {
            Initialize();
            base.LoadedGame();
        }

        /// <summary>
        /// 每帧更新
        /// </summary>
        public override void GameComponentTick()
        {
            base.GameComponentTick();

            // 每500帧检查一次（约8秒）
            if (Find.TickManager.TicksGame % 500 == 0)
            {
                TryTriggerCombatPanic();
            }
        }

        /// <summary>
        /// 尝试触发战斗惊慌崩溃
        /// </summary>
        private void TryTriggerCombatPanic()
        {
            // 获取所有拥有创伤应激特性的角色
            List<Pawn> allPawns = PawnsFinder.AllMaps_SpawnedPawnsInFaction(Faction.OfPlayer).ToList();
            TraitDef csyjTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_CSYJ");

            if (csyjTraitDef == null)
            {
                return;
            }

            foreach (Pawn pawn in allPawns)
            {
                // 检查角色是否拥有创伤应激特性
                if (pawn.story == null || !pawn.story.traits.HasTrait(csyjTraitDef))
                {
                    continue;
                }

                // 检查基本条件
                if (!pawn.Spawned || pawn.Downed || pawn.Dead || pawn.InMentalState)
                {
                    continue;
                }

                // 随机概率检查（10%）
                if (!Rand.Chance(0.1f))
                {
                    continue;
                }

                // 使用原版懦夫的战斗判定机制
                if (InCombatUsingCowardMechanic(pawn))
                {
                    // 触发惊慌崩溃精神状态
                    TriggerCombatPanic(pawn);
                }
            }
        }

        /// <summary>
        /// 检查角色是否在战斗中
        /// 基于原版特性拓展懦夫的战斗判定机制
        /// </summary>
        private bool InCombatUsingCowardMechanic(Pawn pawn)
        {
            // 获取攻击目标缓存
            AttackTargetsCache attackTargetsCache = pawn.Map.attackTargetsCache;
            if (attackTargetsCache == null)
            {
                return false;
            }

            // 获取潜在攻击目标
            List<IAttackTarget> potentialTargets = attackTargetsCache.GetPotentialTargetsFor(pawn);
            if (potentialTargets == null)
            {
                return false;
            }

            // 筛选有效的攻击目标
            List<Thing> validTargets = potentialTargets
                .Where(target =>
                {
                    // 检查目标是否是有效的
                    Thing targetThing = target.Thing;
                    if (targetThing == null || targetThing.DestroyedOrNull())
                    {
                        return false;
                    }

                    // 检查目标是否是角色
                    Pawn targetPawn = targetThing as Pawn;
                    if (targetPawn != null)
                    {
                        // 角色必须是活的
                        if (targetPawn.Dead || targetPawn.Downed)
                        {
                            return false;
                        }
                    }

                    // 检查距离（15格范围内，距离平方<225）
                    if (targetThing.Position.DistanceToSquared(pawn.Position) >= 225f)
                    {
                        return false;
                    }

                    // 检查是否有视线
                    if (!GenSight.LineOfSight(targetThing.Position, pawn.Position, pawn.Map))
                    {
                        return false;
                    }

                    return true;
                })
                .Select(target => target.Thing)
                .ToList();

            // 如果有有效的攻击目标，则认为在战斗中
            return validTargets.Count > 0;
        }

        /// <summary>
        /// 触发战斗惊慌崩溃精神状态
        /// </summary>
        private void TriggerCombatPanic(Pawn pawn)
        {
            // 查找战斗惊慌崩溃精神状态定义
            MentalStateDef combatPanicDef = DefDatabase<MentalStateDef>.GetNamedSilentFail("QING_CombatPanic");
            if (combatPanicDef != null)
            {
                // 尝试触发精神状态
                pawn.mindState.mentalStateHandler.TryStartMentalState(combatPanicDef, null, true);
            }
        }

        /// <summary>
        /// 数据持久化
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look<Pawn>(ref csyjPawns, "csyjPawns", LookMode.Reference);
        }

        /// <summary>
        /// 移除已销毁的角色
        /// </summary>
        public void RemoveDestroyedPawn(Pawn pawn)
        {
            csyjPawns.Remove(pawn);
        }
    }
}