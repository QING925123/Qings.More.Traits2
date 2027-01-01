using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class TraitHediffRuntimeInstance : IExposable
    {
        #region 健康状态移除

        /// <summary>只释放本来源，无法确认所有权的旧档状态保留。</summary>
        private bool RemoveHediffFromPawn(Pawn target, HediffDef hediffDef)
        {
            var hediffs = target?.health?.hediffSet?.hediffs;
            if (hediffs == null || hediffDef == null) return false;

            // 直接遍历 List，避免每次轮询把枚举器装箱。仍在扫描结束后统一移除。
            List<Hediff>? remove = null;
            foreach (var hediff in hediffs)
            {
                if (hediff.def != hediffDef) continue;
                var source = FindTraitSource(hediff);
                if (source != null)
                {
                    if (target == pawn && source.HasSource(pawn, traitDef))
                        hediff.TryGetComp<HediffComp_TraitDraftVisualEffect>()?.Deactivate();
                    if (!source.HasSource(pawn, traitDef)) continue;
                    ownedInstances?.Remove(hediff);
                    if (!source.ReleaseSource(pawn, traitDef)) continue;
                }
                else
                {
                    continue;
                }

                (remove ??= []).Add(hediff);
            }

            if (remove == null) return false;
            foreach (var hediff in remove)
                using (PerfMonitor.MeasureRemoval(hediff.def.defName, target))
                    target.health.RemoveHediff(hediff);
            return true;
        }

        /// <summary>
        /// 移除某个配置的所有健康状态
        /// </summary>
        internal void RemoveAllHediffsForApplication(HediffApplicationConfig config)
        {
            using var sample = PerfMonitor.Measure(PerfModule.HediffRemove);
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
            if (config.affectSelf && !config.IsRadiusEffect)
            {
                RemoveHediffFromPawn(pawn, config.hediffDef);
            }
        }

        /// <summary>
        /// 清理已失效的受影响目标
        /// </summary>
        private void CleanupAffectedPawns(HediffApplicationConfig only = null, HashSet<Pawn> valid = null)
        {
            // 无范围目标的常见路径：不遍历配置，也不创建空集合。
            if (affectedPawns == null || affectedPawns.Count == 0 || extension?.hediffApplications == null) return;

            using var sample = PerfMonitor.Measure(PerfModule.TargetCleanup);
            foreach (var config in extension.hediffApplications)
            {
                if (only != null && config != only) continue;
                if (config?.hediffDef == null || !affectedPawns.TryGetValue(config.hediffDef, out var set) ||
                    set == null || set.Count == 0) continue;

                // 首次发现失效目标才分配局部快照，避免共享缓冲在移除回调重入时被覆盖。
                List<Pawn>? toRemove = null;
                bool wholeMap = config.affectWholeMap;
                float radiusSquared = config.effectRadius * config.effectRadius;
                foreach (var p in set)
                {
                    bool invalid = valid != null
                        ? !valid.Contains(p)
                        : p == null || p.Dead || !p.Spawned || p.Map != pawn.Map ||
                          (!wholeMap && config.effectRadius > 0 && pawn.Map != null &&
                           DistanceSquared(p.Position, pawn.Position) > radiusSquared);
                    if (invalid)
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
            if (extension?.hediffApplications == null || pawn?.story?.traits?.HasTrait(traitDef) != true)
                return;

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
