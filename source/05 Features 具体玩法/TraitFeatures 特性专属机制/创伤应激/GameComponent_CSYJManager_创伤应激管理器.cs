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
        // 检测与只读说明共用门槛，避免平衡改动后面板失真。
        internal const int CheckTicks = 500;
        internal const float PanelRadius = 15f;
        internal const float PanicChance = 0.1f;
        /// <summary>
        /// 拥有创伤应激特性的角色集合
        /// </summary>
        private HashSet<Pawn> csyjPawns = [];

        /// <summary>
        /// 构造函数
        /// </summary>
        public GameComponent_CSYJManager()
        {
        }

        /// <summary>
        /// 构造函数
        /// </summary>
        public GameComponent_CSYJManager(Game _)
        {
        }

        /// <summary>
        /// 初始化
        /// </summary>
        private void Initialize()
        {
            csyjPawns ??= [];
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

        #region 统一调度器入口

        /// <summary>
        /// 由 UnifiedTickScheduler 每500tick调用
        /// 替代原来的 GameComponentTick
        /// </summary>
        public static void DoTick()
        {
            Current.Game?.GetComponent<GameComponent_CSYJManager>()?.DoTickInternal();
        }

        #endregion

        /// <summary>
        /// 内部Tick逻辑
        /// </summary>
        private void DoTickInternal()
        {
            if (PeriodicHolders.HasTrauma()) TryTriggerCombatPanic();
        }

        /// <summary>
        /// 尝试触发战斗惊慌崩溃
        ///
        /// 性能优化：直接遍历IEnumerable，避免创建List副本和GC压力
        /// </summary>
        private void TryTriggerCombatPanic()
        {
            // ✅ 性能优化：直接遍历IEnumerable，不创建List副本
            var allPawns = PawnsFinder.AllMaps_SpawnedPawnsInFaction(Faction.OfPlayer);

            foreach (Pawn pawn in allPawns)
            {
                // 检查角色是否拥有创伤应激特性（使用缓存系统优化，O(1)查找）
                if (!QING_TraitCache.HasTrait(pawn, "QING_CSYJ"))
                {
                    continue;
                }

                // 检查基本条件
                if (!pawn.Spawned || pawn.Downed || pawn.Dead || pawn.InMentalState)
                {
                    continue;
                }

                // 使用联机兼容的确定性概率判断，确保联机同步
                if (!MPSafeRandom.Chance(PanicChance, pawn, "CombatPanicCheck"))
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
            List<Thing> validTargets = [.. potentialTargets
                .Where(target =>
                {
                    // 检查目标是否是有效的
                    Thing targetThing = target.Thing;
                    if (targetThing == null || targetThing.DestroyedOrNull())
                    {
                        return false;
                    }

                    // 检查目标是否是角色
                    if (targetThing is Pawn targetPawn)
                    {
                        // 角色必须是活的
                        if (targetPawn.Dead || targetPawn.Downed)
                        {
                            return false;
                        }
                    }

                    // 检查距离（15格范围内，距离平方<225）
                    if (targetThing.Position.DistanceToSquared(pawn.Position) >= PanelRadius * PanelRadius)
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
                .Select(target => target.Thing)];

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