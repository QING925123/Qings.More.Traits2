using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class GameComponent_HediffExtension : GameComponent
    {
        #region 实例管理

        /// <summary>
        /// 更新角色的特性健康状态（添加特性时调用）
        /// 修复说明：必须传入traitDef参数，避免无差别清理该pawn的所有RuntimeInstance
        /// 原bug：不传traitDef时RemovePawn会移除该pawn的所有实例（包括其他特性的），
        ///       导致其他特性的Hediff被连锁清理
        /// </summary>
        public void UpdatePawn(Pawn pawn, TraitDef traitDef = null)
        {
            if (pawn == null) return;

            RemovePawn(pawn, traitDef);
            CachePawn(pawn);

            if (RuntimeInstances != null)
            {
                if (runtimeInstancesIndex.TryGetValue(pawn, out var instances))
                {
                    foreach (var inst in instances)
                    {
                        inst?.Tick(true);
                    }
                }
            }
        }

        /// <summary>
        /// 移除角色的所有运行时实例（移除特性时调用）
        /// 修复：增加 UnregisterFromEventBuckets 调用，防止已移除实例残留在事件桶中
        /// </summary>
        public void RemovePawn(Pawn pawn, TraitDef traitDef = null)
        {
            if (RuntimeInstances == null) return;

            for (int i = RuntimeInstances.Count - 1; i >= 0; i--)
            {
                var inst = RuntimeInstances[i];
                if (inst?.pawn == pawn && (traitDef == null || inst.traitDef == traitDef))
                {
                    CleanupInstance(inst);
                    // ✅ 核心修复：从事件桶中注销，避免已移除的实例仍被事件触发
                    // 原代码缺少这一步，导致特性移除后事件桶仍持有引用，存在潜在隐患
                    UnregisterFromEventBuckets(inst);
                    RuntimeInstances.RemoveAt(i);

                    // ✅ V2.0优化：从ConditionalWeakTable索引中移除
                    if (runtimeInstancesIndex.TryGetValue(pawn, out var instances))
                    {
                        instances.Remove(inst);
                        if (instances.Count == 0)
                            runtimeInstancesIndex.Remove(pawn);
                    }
                }
            }
        }

        #endregion

        #region Hediff清理

        /// <summary>
        /// 清理运行时实例产生的所有健康状态
        /// 修复说明：改为无条件移除，不再依赖sourceComp来源匹配
        /// 原因：某些边缘情况下sourcePawn可能为null或引用丢失，
        ///       导致旧的条件过滤无法匹配到需要清理的Hediff
        /// 
        /// 新增修复（共鸣机制）：增加按 sourceTraitDef 匹配的兜底清理，
        ///       确保移除休眠代谢等特性时，通过共鸣获得的亢进代谢状态等被彻底清理
        /// </summary>
        private void CleanupInstance(TraitHediffRuntimeInstance instance)
        {
            if (instance == null) return;

            var pawn = instance.pawn;
            var traitDef = instance.traitDef;

            if (instance.extension?.hediffApplications != null)
            {
                foreach (var config in instance.extension.hediffApplications)
                {
                    if (config?.hediffDef == null) continue;

                    if (config.affectSelf && pawn?.health?.hediffSet != null)
                    {
                        var hediffsToRemove = pawn.health.hediffSet.hediffs
                            .Where(h => h.def == config.hediffDef)
                            .ToList();

                        foreach (var hediff in hediffsToRemove)
                        {
                            pawn.health.RemoveHediff(hediff);
                        }
                    }

                    if (config.effectRadius > 0 || config.affectWholeMap)
                    {
                        CleanupRadiusEffectsUnconditional(pawn, config);
                    }
                }
            }

            // ✅ 核心修复：按来源标记兜底清理（共鸣机制专用）
            // 扫描 pawn 身上所有带有 HediffComp_TraitSource 的 hediff，
            // 只要 sourceTraitDef == 本实例的 traitDef 就移除
            // 这确保了：即使配置列表中没有列出该 hediffDef（如共鸣获得的状态），
            // 只要是通过本特性赋予的（有来源标记），就会被彻底清理
            if (pawn?.health?.hediffSet != null && traitDef != null)
            {
                var sourceMarkedHediffs = new List<Hediff>();
                foreach (var hediff in pawn.health.hediffSet.hediffs)
                {
                    if (hediff == null) continue;

                    var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
                    if (sourceComp != null && sourceComp.sourceTraitDef == traitDef)
                    {
                        sourceMarkedHediffs.Add(hediff);
                    }
                }

                foreach (var hediff in sourceMarkedHediffs)
                {
                    pawn.health.RemoveHediff(hediff);
                }

                if (Qing_Mod.Settings.ShowDebugLog && sourceMarkedHediffs.Count > 0)
                {
                    LogUtil.Message($"[HediffExtension] CleanupInstance来源标记兜底：" +
                                  $"移除了 {pawn.LabelShort} 身上 {sourceMarkedHediffs.Count} 个" +
                                  $"来自特性[{traitDef.defName}]的健康状态");
                }
            }
        }

        /// <summary>
        /// 清理范围效果
        /// </summary>
        private void CleanupRadiusEffects(Pawn source, HediffApplicationConfig config)
        {
            if (source?.Map == null) return;

            var mapPawns = source.Map.mapPawns;
            if (mapPawns == null) return;

            var allPawns = mapPawns.AllPawnsSpawned;
            if (allPawns == null) return;

            foreach (var target in allPawns)
            {
                if (target == source) continue;

                var hediff = target.health?.hediffSet?.GetFirstHediffOfDef(config.hediffDef);
                if (hediff?.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == source)
                {
                    target.health.RemoveHediff(hediff);
                }
            }
        }

        /// <summary>
        /// 无条件清理范围效果（不检查sourceComp来源标记）
        /// 用于CleanupInstance中确保彻底清理所有残留的Hediff
        ///
        /// 使用场景：当sourceComp.sourcePawn为null或引用丢失时，
        /// 原有的CleanupRadiusEffects无法匹配到需要清理的Hediff
        /// </summary>
        private void CleanupRadiusEffectsUnconditional(Pawn source, HediffApplicationConfig config)
        {
            if (source?.Map == null) return;

            var mapPawns = source.Map.mapPawns;
            if (mapPawns == null) return;

            var allPawns = mapPawns.AllPawnsSpawned;
            if (allPawns == null) return;

            foreach (var target in allPawns)
            {
                if (target == source) continue;

                // 无条件按defName移除所有匹配的Hediff，不验证来源标记
                var hediffsToRemove = target.health?.hediffSet?.hediffs?
                    .Where(h => h.def == config.hediffDef)
                    .ToList();

                if (hediffsToRemove != null)
                {
                    foreach (var hediff in hediffsToRemove)
                    {
                        target.health.RemoveHediff(hediff);
                    }
                }
            }
        }

        #endregion

        #region 静态访问方法

        /// <summary>
        /// 获取管理器实例
        /// </summary>
        public static GameComponent_HediffExtension GetManager()
        {
            if (Instance == null && Current.Game != null)
            {
                Instance = Current.Game.GetComponent<GameComponent_HediffExtension>();
            }
            return Instance;
        }

        /// <summary>
        /// 注册角色（特性添加时调用）
        /// 修复说明：增加traitDef参数用于精确更新，避免无差别清理其他特性的实例
        /// </summary>
        public static void RegisterPawn(Pawn pawn, TraitDef traitDef = null)
        {
            if (pawn == null || pawn.story?.traits == null) return;

            var manager = GetManager();

            // 处理健康状态
            if (manager != null)
            {
                // 通过管理器处理（传入traitDef实现精确更新）
                manager.UpdatePawn(pawn, traitDef);

                // 如果游戏还未进入 Playing 状态，仍然加入待注册队列
                // 确保游戏开始后再次检查
                if (Current.ProgramState != ProgramState.Playing)
                {
                    manager.pendingPawns?.Add(pawn);
                }
            }
            else
            {
                // 没有管理器时，直接处理健康状态
                // 这在角色创建页面很常见，因为Game还未初始化
                ProcessPawnHealthStates(pawn);
            }
        }

        /// <summary>
        /// 直接处理角色的健康状态
        /// 用于游戏初始化前的场景，如角色创建页面
        /// </summary>
        private static void ProcessPawnHealthStates(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null) return;

            // 在剧本编辑器场景中，完全跳过健康状态处理
            // 因为此时游戏还没有开始，角色也没有完全初始化
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            var allTraits = pawn.story.traits.allTraits;
            if (allTraits == null) return;

            foreach (var trait in allTraits)
            {
                if (trait == null || trait.Suppressed) continue;

                var ext = trait.def?.GetModExtension<TraitHediffExtension>();
                if (ext == null || ext.hediffApplications == null || ext.hediffApplications.Count == 0) continue;

                // 创建临时实例处理健康状态
                var tempInstance = new TraitHediffRuntimeInstance(pawn, trait.def, ext);
                tempInstance.Tick(true); // 强制模式，立即应用
            }
        }

        /// <summary>
        /// 注销角色（特性移除时调用）
        /// </summary>
        public static void UnregisterPawn(Pawn pawn, TraitDef traitDef = null)
        {
            GetManager()?.RemovePawn(pawn, traitDef);
        }

        /// <summary>
        /// 通知击杀事件
        /// </summary>
        public static void NotifyKill(Pawn killer, Pawn victim)
        {
            var manager = GetManager();
            if (manager == null || manager.RuntimeInstances == null || manager.RuntimeInstances.Count == 0) return;

            try
            {
                if (killer == null) return;

                if (manager.runtimeInstancesIndex.TryGetValue(killer, out var instances))
                {
                    foreach (var inst in instances)
                    {
                        if (inst != null)
                        {
                            inst.NotifyKilled(victim);
                            inst.Tick(true);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] NotifyKill error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// 通知角色死亡
        /// 修复：死亡时立即移除该角色的所有运行时实例，避免死引用残留并写入存档
        /// 原逻辑只调用了 OnPawnDeath 清理 hediff，实例本身要等每60tick的 CleanupInvalidInstances 才被移除，
        /// 若角色死亡后立即保存游戏，Scribe_References 会把无法解析的死引用写进存档导致读档报错
        /// </summary>
        public static void NotifyPawnDeath(Pawn pawn)
        {
            var manager = GetManager();
            if (manager?.RuntimeInstances == null) return;

            // 1. 先执行各实例的死亡清理（清理 removeAfterDeath 配置的范围内效果）
            if (manager.runtimeInstancesIndex.TryGetValue(pawn, out var instances))
            {
                foreach (var inst in instances)
                {
                    try { inst?.OnPawnDeath(); }
                    catch (Exception ex) { LogUtil.Error($"[QING_Traits] OnPawnDeath error: {ex.Message}"); }
                }
            }

            // 2. 移除该 pawn 的所有实例引用（含事件桶与索引），防止死引用写入存档
            bool removed = false;
            for (int i = manager.RuntimeInstances.Count - 1; i >= 0; i--)
            {
                var inst = manager.RuntimeInstances[i];
                if (inst?.pawn == pawn)
                {
                    manager.UnregisterFromEventBuckets(inst);
                    manager.RuntimeInstances.RemoveAt(i);
                    removed = true;
                }
            }
            manager.runtimeInstancesIndex.Remove(pawn);

            // 3. 与 CleanupInvalidInstances 保持一致：殖民地缓存失效 + 全量检查
            if (removed)
            {
                QING_TraitCache.InvalidateColonyCache();
                TriggerFullHediffCheck();
            }
        }

        /// <summary>
        /// 通知角色离开地图
        /// </summary>
        public static void NotifyPawnLeftMap(Pawn pawn)
        {
            var manager = GetManager();
            if (manager?.RuntimeInstances == null) return;

            if (manager.runtimeInstancesIndex.TryGetValue(pawn, out var instances))
            {
                foreach (var inst in instances)
                {
                    inst?.OnLeftMap();
                }
            }
        }

        /// <summary>
        /// 获取指定Pawn的所有运行时实例（O(1)索引查找，零GC分配）
        /// 供外部类（Qing_TraitManager、EventManager等）调用，替代 .Where().ToList() 模式
        /// </summary>
        internal static bool TryGetInstancesForPawn(Pawn pawn, out HashSet<TraitHediffRuntimeInstance> instances)
        {
            var manager = GetManager();
            if (manager == null || manager.runtimeInstancesIndex == null)
            {
                instances = null;
                return false;
            }
            return manager.runtimeInstancesIndex.TryGetValue(pawn, out instances);
        }

        #endregion
    }
}
