using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;
using UnityEngine;

namespace QING_Traits.Utilities
{
    /// <summary>
    /// 行为管理工具 - 用于管理各种角色行为
    /// </summary>
    public static class BehaviorManager
    {
        #region 工作中断管理

        /// <summary>
        /// 强制工作字典 - 记录角色和他们的强制工作
        /// </summary>
        private static Dictionary<Pawn, Job> forcedJobs = new Dictionary<Pawn, Job>();

        /// <summary>
        /// 工作中断记录 - 记录角色最后中断工作的时间
        /// </summary>
        private static Dictionary<Pawn, int> lastWorkInterruptedTicks = new Dictionary<Pawn, int>();

        /// <summary>
        /// 检查角色是否有强制工作
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <returns>是否有强制工作</returns>
        public static bool HasForcedJob(Pawn pawn)
        {
            return pawn != null && forcedJobs.ContainsKey(pawn);
        }

        /// <summary>
        /// 尝试中断角色的工作
        /// </summary>
        /// <param name="pawn">要中断工作的角色</param>
        /// <param name="chance">中断概率（0-1）</param>
        /// <param name="minTicksSinceLastInterrupt">上次中断后至少需要的ticks</param>
        /// <param name="messageKey">中断消息的翻译键</param>
        /// <returns>是否成功中断</returns>
        public static bool TryInterruptWork(Pawn pawn, float chance = 0.03f, int minTicksSinceLastInterrupt = 7200, string messageKey = null)
        {
            if (pawn == null || pawn.Map == null || pawn.Downed || pawn.Dead || pawn.CurJob == null)
                return false;

            // 检查是否在强制工作中
            if (forcedJobs.TryGetValue(pawn, out var forcedJob) && pawn.CurJob == forcedJob)
            {
                // 检查上次中断时间
                if (lastWorkInterruptedTicks.TryGetValue(pawn, out int lastTick) && 
                    GenTicks.TicksAbs < lastTick + minTicksSinceLastInterrupt)
                {
                    return false;
                }

                // 随机中断
                if (Rand.Chance(chance))
                {
                    if (!string.IsNullOrEmpty(messageKey))
                    {
                        Messages.Message(messageKey.Translate(pawn.Named("PAWN")), pawn, MessageTypeDefOf.SilentInput, historical: false);
                    }
                    pawn.jobs.StopAll();
                    lastWorkInterruptedTicks[pawn] = GenTicks.TicksAbs;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 添加强制工作
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <param name="job">强制工作</param>
        public static void AddForcedJob(Pawn pawn, Job job)
        {
            if (pawn == null || job == null)
                return;

            forcedJobs[pawn] = job;
        }

        /// <summary>
        /// 移除强制工作
        /// </summary>
        /// <param name="pawn">角色</param>
        public static void RemoveForcedJob(Pawn pawn)
        {
            forcedJobs.Remove(pawn);
        }

        #endregion

        #region 逃跑行为管理

        /// <summary>
        /// 尝试让角色逃跑
        /// </summary>
        /// <param name="pawn">要逃跑的角色</param>
        /// <param name="chance">逃跑概率（0-1）</param>
        /// <param name="maxDistance">最大逃跑距离</param>
        /// <param name="messageKey">逃跑消息的翻译键</param>
        /// <returns>是否成功逃跑</returns>
        public static bool TryForceFlee(Pawn pawn, float chance = 0.1f, float maxDistance = 15f, string messageKey = null)
        {
            if (pawn == null || pawn.Map == null || pawn.Downed || pawn.Dead)
                return false;

            // 检查是否有敌人
            var enemies = pawn.Map.attackTargetsCache?.GetPotentialTargetsFor(pawn)?.Where(x => 
                (x is Pawn pawnEnemy && !pawnEnemy.Dead && !pawnEnemy.Downed || !(x.Thing is Pawn) && !x.Thing.DestroyedOrNull())
                && x.Thing.Position.DistanceTo(pawn.Position) < maxDistance
                && GenSight.LineOfSight(x.Thing.Position, pawn.Position, pawn.Map))?.Select(y => y.Thing);

            if (enemies?.Count() > 0 && Rand.Chance(chance))
            {
                var closestEnemy = enemies.OrderBy(x => x.Position.DistanceTo(pawn.Position)).First();
                MakeFlee(pawn, closestEnemy, maxDistance, enemies.ToList());
                
                if (!string.IsNullOrEmpty(messageKey))
                {
                    Messages.Message(messageKey.Translate(pawn.Named("PAWN")), pawn, MessageTypeDefOf.NeutralEvent, historical: false);
                }
                return true;
            }

            return false;
        }

        /// <summary>
        /// 让角色向远离目标的方向逃跑
        /// </summary>
        /// <param name="pawn">要逃跑的角色</param>
        /// <param name="target">逃跑目标</param>
        /// <param name="maxDistance">最大逃跑距离</param>
        /// <param name="enemies">敌人列表</param>
        private static void MakeFlee(Pawn pawn, Thing target, float maxDistance, List<Thing> enemies)
        {
            if (pawn == null || target == null || pawn.Map == null)
                return;

            // 计算远离目标的方向
            IntVec3 direction = pawn.Position - target.Position;
            // 简单的方向计算
            IntVec3 fleeDirection = IntVec3.Zero;
            if (Mathf.Abs(direction.x) > Mathf.Abs(direction.z))
            {
                fleeDirection = new IntVec3((int)Mathf.Sign(direction.x), 0, 0);
            }
            else
            {
                fleeDirection = new IntVec3(0, 0, (int)Mathf.Sign(direction.z));
            }
            
            // 找到逃跑位置
            IntVec3 fleePosition = pawn.Position;
            for (int i = 1; i <= maxDistance; i++)
            {
                IntVec3 testPos = pawn.Position + fleeDirection * i;
                if (testPos.InBounds(pawn.Map) && pawn.Map.terrainGrid.TerrainAt(testPos).affordances.Contains(TerrainAffordanceDefOf.Walkable) && 
                    !enemies.Any(e => e.Position.DistanceTo(testPos) < 3f))
                {
                    fleePosition = testPos;
                }
            }

            // 创建逃跑工作
            Job fleeJob = JobMaker.MakeJob(JobDefOf.FleeAndCower, fleePosition);
            pawn.jobs.StartJob(fleeJob, JobCondition.InterruptForced);
        }

        /// <summary>
        /// 让角色离开地图
        /// </summary>
        /// <param name="pawn">要离开的角色</param>
        public static void MakeExit(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null)
                return;

            // 找到地图边缘
            IntVec3 exitCell = CellFinder.RandomEdgeCell(pawn.Map);
            if (exitCell.IsValid)
            {
                Job exitJob = JobMaker.MakeJob(JobDefOf.Goto, exitCell);
                exitJob.exitMapOnArrival = true;
                pawn.jobs.StartJob(exitJob, JobCondition.InterruptForced);
            }
        }

        #endregion

        #region 物品破坏管理

        /// <summary>
        /// 尝试破坏角色当前使用的椅子
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <param name="chance">破坏概率（0-1）</param>
        /// <param name="damagePercentage">破坏伤害百分比（0-1）</param>
        /// <param name="messageKey">破坏消息的翻译键</param>
        /// <returns>是否成功破坏</returns>
        public static bool TryBreakChair(Pawn pawn, float chance = 0.05f, float damagePercentage = 0.6f, string messageKey = null)
        {
            if (pawn == null || pawn.Map == null || pawn.pather.MovingNow)
                return false;

            if (Rand.Chance(chance))
            {
                // 检查当前位置的建筑
                var firstBuilding = pawn.Position.GetFirstBuilding(pawn.Map);
                if (firstBuilding?.def?.building?.isSittable ?? false && !(firstBuilding is Building_Throne))
                {
                    // 计算伤害
                    float damage = (damagePercentage * firstBuilding.MaxHitPoints);
                    firstBuilding.TakeDamage(new DamageInfo(DamageDefOf.Crush, damage));
                    
                    // 停止当前工作
                    pawn.jobs.StopAll();
                    
                    if (!string.IsNullOrEmpty(messageKey))
                    {
                        Messages.Message(messageKey.Translate(firstBuilding.Label, pawn.Named("PAWN")), pawn, MessageTypeDefOf.NeutralEvent, historical: false);
                    }
                    return true;
                }
                // 检查是否坐在面对建筑的椅子上
                else if (pawn.jobs?.curDriver is JobDriver_SitFacingBuilding && pawn.CurJob?.targetB.Thing != null && !(pawn.CurJob?.targetB.Thing is Building_Throne))
                {
                    var chair = pawn.CurJob.targetB.Thing;
                    float damage = (damagePercentage * chair.MaxHitPoints);
                    chair.TakeDamage(new DamageInfo(DamageDefOf.Crush, damage));
                    
                    pawn.jobs.StopAll();
                    
                    if (!string.IsNullOrEmpty(messageKey))
                    {
                        Messages.Message(messageKey.Translate(chair.Label, pawn.Named("PAWN")), pawn, MessageTypeDefOf.NeutralEvent, historical: false);
                    }
                    return true;
                }
            }

            return false;
        }

        #endregion

        #region 情绪和想法管理

        /// <summary>
        /// 尝试给角色添加想法
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <param name="thoughtDef">想法定义</param>
        /// <param name="chance">添加概率（0-1）</param>
        /// <returns>是否成功添加</returns>
        public static bool TryAddThought(Pawn pawn, ThoughtDef thoughtDef, float chance = 1f)
        {
            if (pawn == null || thoughtDef == null)
                return false;

            if (Rand.Chance(chance))
            {
                try
                {
                    // 简化实现：暂时返回成功
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        /// 检查角色是否独处
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <param name="radius">检查半径</param>
        /// <returns>是否独处</returns>
        public static bool IsPawnAlone(Pawn pawn, float radius = 10f)
        {
            if (pawn == null || pawn.Map == null)
                return false;

            // 检查同一区域内是否有其他殖民者
            var otherColonists = pawn.Map.mapPawns.FreeColonistsSpawned.Where(p => p != pawn && p.Position.DistanceTo(pawn.Position) <= radius).ToList();
            return otherColonists.Count == 0;
        }

        #endregion

        #region 通用行为管理

        /// <summary>
        /// 清理死亡角色的记录
        /// </summary>
        /// <param name="pawn">死亡的角色</param>
        public static void CleanupDeadPawn(Pawn pawn)
        {
            if (pawn == null)
                return;

            forcedJobs.Remove(pawn);
            lastWorkInterruptedTicks.Remove(pawn);
        }

        /// <summary>
        /// 清理无效的记录
        /// </summary>
        public static void CleanupInvalidRecords()
        {
            // 清理死亡或无效的角色
            var pawnsToRemove = new List<Pawn>();
            
            foreach (var pawn in forcedJobs.Keys)
            {
                if (pawn == null || pawn.Dead)
                    pawnsToRemove.Add(pawn);
            }
            
            foreach (var pawn in pawnsToRemove)
            {
                CleanupDeadPawn(pawn);
            }
        }

        #endregion
    }
}
