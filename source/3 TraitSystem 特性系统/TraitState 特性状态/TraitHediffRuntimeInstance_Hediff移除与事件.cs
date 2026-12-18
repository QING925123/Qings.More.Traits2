using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class TraitHediffRuntimeInstance : IExposable
    {
        #region 健康状态移除

        /// <summary>
        /// 宽松模式移除健康状态（用于存档校验清理）
        /// 不检查来源标记(HediffComp_TraitSource)，直接按defName移除所有匹配的状态
        ///
        /// 使用原因：旧存档中的共鸣/依赖类健康状态可能是在添加来源标记功能之前产生的，
        /// 或者来源信息在序列化过程中丢失(sourcePawn=null)，导致标准移除方法无法匹配
        /// </summary>
        private void RemoveHediffFromPawnLoose(Pawn target, HediffDef hediffDef)
        {
            if (target?.health?.hediffSet == null || hediffDef == null) return;

            // 仅命中时分配，保留先收集、后移除的顺序，以免回调改动原集合。
            List<Hediff>? hediffsToRemove = null;

            foreach (var h in target.SafeGetHediffs())
            {
                // 宽松匹配：只检查defName，不检查来源标记
                if (h.def == hediffDef)
                {
                    (hediffsToRemove ??= []).Add(h);
                }
            }

            if (hediffsToRemove == null) return;
            foreach (var h in hediffsToRemove)
            {
                target.health.RemoveHediff(h);
            }
        }

        /// <summary>
        /// 移除指定角色的健康状态（智能降级模式）
        ///
        /// 移除策略（两级匹配）：
        /// 1. 严格模式：优先移除带有来源标记且来源匹配的健康状态
        ///    - 避免误删其他mod或原版产生的同名健康状态
        /// 2. 宽松降级：如果严格模式未找到任何匹配项，则按defName移除所有匹配状态
        ///    - 处理旧存档中缺失来源标记的残留健康状态
        /// </summary>
        private void RemoveHediffFromPawn(Pawn target, HediffDef hediffDef)
        {
            if (target?.health?.hediffSet == null || hediffDef == null) return;

            // 仅命中时分配，保留先收集、后移除的顺序，以免回调改动原集合。
            List<Hediff>? hediffsToRemove = null;
            bool hasAnyMatch = false; // 记录是否找到任何匹配defName的状态

            foreach (var h in target.SafeGetHediffs())
            {
                if (h.def == hediffDef)
                {
                    hasAnyMatch = true;

                    // 严格模式：检查来源标记
                    var sourceComp = h.TryGetComp<HediffComp_TraitSource>();
                    if (sourceComp != null && sourceComp.sourcePawn == pawn)
                    {
                        (hediffsToRemove ??= []).Add(h);
                    }
                }
            }

            // 宽松降级：严格模式没找到任何可移除的项，但目标身上确实存在该状态
            // 说明是旧存档中的残留状态（没有来源标记或来源信息丢失），直接全部移除
            if (hediffsToRemove == null && hasAnyMatch)
            {
                foreach (var h in target.SafeGetHediffs())
                {
                    if (h.def == hediffDef)
                    {
                        (hediffsToRemove ??= []).Add(h);
                    }
                }
            }

            if (hediffsToRemove == null) return;
            foreach (var h in hediffsToRemove)
            {
                target.health.RemoveHediff(h);
            }
        }

        /// <summary>
        /// 移除某个配置的所有健康状态
        /// </summary>
        private void RemoveAllHediffsForApplication(HediffApplicationConfig config)
        {
            // 清理路径不创建范围集合；没有范围目标时仍须继续清理自身效果。
            if (affectedPawns != null && affectedPawns.TryGetValue(config.hediffDef, out var set) && set != null)
            {
                foreach (var p in set)
                {
                    if (p != null)
                    {
                        RemoveHediffFromPawn(p, config.hediffDef);
                    }
                }
                set.Clear();
            }

            // 清理自身
            if (config.affectSelf)
            {
                RemoveHediffFromPawn(pawn, config.hediffDef);
            }
        }

        /// <summary>
        /// 清理已失效的受影响目标
        /// </summary>
        private void CleanupAffectedPawns()
        {
            // 无范围目标的常见路径：不遍历配置，也不创建空集合。
            if (affectedPawns == null || affectedPawns.Count == 0 || extension?.hediffApplications == null) return;

            using var sample = PerfMonitor.Measure(PerfModule.TargetCleanup);
            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null || !affectedPawns.TryGetValue(config.hediffDef, out var set) ||
                    set == null || set.Count == 0) continue;

                // 首次发现失效目标才分配局部快照，避免共享缓冲在移除回调重入时被覆盖。
                List<Pawn>? toRemove = null;
                bool wholeMap = config.affectWholeMap;
                float radiusSquared = config.effectRadius * config.effectRadius;
                foreach (var p in set)
                {
                    if (p == null || p.Dead || p.Map != pawn.Map ||
                        (!wholeMap && config.effectRadius > 0 && pawn.Map != null &&
                         DistanceSquared(p.Position, pawn.Position) > radiusSquared))
                    {
                        if (p != null && p.Dead && !config.removeAfterDeath) continue;
                        (toRemove ??= []).Add(p);
                    }
                }

                if (toRemove == null) continue;
                // 批量移除失效目标
                foreach (var invalidPawn in toRemove)
                {
                    RemoveHediffFromPawn(invalidPawn, config.hediffDef);
                    set.Remove(invalidPawn);
                    PerfMonitor.Add(PerfCounter.RadiusRemoved);
                }
            }
        }

        #endregion

        #region 事件通知

        /// <summary>
        /// 通知击杀事件
        /// </summary>
        public void NotifyKilled(Pawn victim)
        {
            if (extension?.hediffApplications == null) return;

            lastKillTicks ??= [];

            foreach (var config in extension.hediffApplications)
            {
                if (config?.activateOnKill != true) continue;

                // 检查击杀对象类型
                if (config.killMustBeHumanlike && !victim.RaceProps.Humanlike) continue;
                if (config.killMustBeAnimal && !victim.RaceProps.Animal) continue;
                if (config.killMustBeMechanoid && !victim.RaceProps.IsMechanoid) continue;

                // 记录击杀时间
                lastKillTicks[config.hediffDef] = GenTicks.TicksGame;
            }
        }

        /// <summary>
        /// 当角色死亡时的清理逻辑
        /// </summary>
        public void OnPawnDeath()
        {
            if (extension?.hediffApplications == null) return;

            foreach (var config in extension.hediffApplications)
            {
                if (!config.removeAfterDeath) continue;

                // 清理辐射给其他人的状态
                if (pawn.Map != null)
                {
                    // ✅ 性能优化：直接遍历缓存的List，避免ToList()内存分配
                    var allPawns = pawn.Map.mapPawns.AllPawnsSpawned;
                    foreach (var other in allPawns)
                    {
                        var h = other.SafeGetFirstHediffOfDef(config.hediffDef);
                        if (h != null && h.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == pawn)
                            other.health.RemoveHediff(h);
                    }
                }

                RemoveAllHediffsForApplication(config);
            }
        }

        /// <summary>
        /// 当角色离开地图时的清理逻辑
        /// </summary>
        public void OnLeftMap()
        {
            CleanupAffectedPawns();
        }

        /// <summary>
        /// 清理所有相关的健康状态
        /// </summary>
        public void Cleanup()
        {
            CleanupAffectedPawns();
        }

        /// <summary>
        /// 重置已一次性赋予的健康状态记录
        /// 当特性被移除后重新添加时，需要清除此记录以允许 applyOnce 配置的Hediff再次被赋予
        ///
        /// 使用场景：
        /// - 特性被移除后重新添加（道具、角色编辑器等）
        /// - 避免因 appliedOnceHediffs 残留导致重复施加特性状态不附加的问题
        /// </summary>
        public void ResetAppliedOnceRecords()
        {
            if (appliedOnceHediffs != null && appliedOnceHediffs.Count > 0)
            {
                appliedOnceHediffs.Clear();
            }
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取受影响角色集合
        /// </summary>
        private HashSet<Pawn> GetAffectedPawnsSet(HediffDef def)
        {
            affectedPawns ??= [];
            if (!affectedPawns.TryGetValue(def, out var set))
                affectedPawns[def] = set = [];
            return set;
        }

        /// <summary>
        /// 检查角色是否受影响
        /// </summary>
        private bool IsPawnAffected(Pawn p, HediffDef def)
        {
            if (affectedPawns == null) return false;
            return affectedPawns.TryGetValue(def, out var set) && set.Contains(p);
        }

        /// <summary>
        /// 获取已显示消息的目标集合
        /// </summary>
        private HashSet<Pawn> GetShownMessageSet(HediffDef def)
        {
            hasShownMessage ??= [];
            if (!hasShownMessage.TryGetValue(def, out var set))
                hasShownMessage[def] = set = [];
            return set;
        }

        #endregion
    }
}
