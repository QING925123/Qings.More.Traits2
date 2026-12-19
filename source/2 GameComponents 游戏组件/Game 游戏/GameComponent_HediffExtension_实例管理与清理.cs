using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class GameComponent_HediffExtension : GameComponent
    {
        #region 实例管理

        /// <summary>
        /// 更新角色的特性健康状态（添加特性时调用）
        /// 已登记的特性保留一次性记录和范围来源。真实移除由 RemovePawn 处理。
        /// </summary>
        public void UpdatePawn(Pawn pawn, TraitDef traitDef = null)
        {
            if (pawn == null) return;

            CachePawn(pawn, activateStatic: false);

            if (!runtimeInstancesIndex.TryGetValue(pawn, out var instances)) return;
            foreach (var inst in instances)
            {
                if (traitDef == null || inst.traitDef == traitDef)
                    inst.Tick(true);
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

        private static void CleanupInstance(TraitHediffRuntimeInstance instance)
        {
            if (instance?.extension?.hediffApplications == null) return;
            foreach (var config in instance.extension.hediffApplications)
            {
                if (config?.hediffDef != null && config.IsRadiusEffect)
                    instance.RemoveAllHediffsForApplication(config);
            }
            TraitHediffUtility.CleanupHediffsBySourceTrait(instance.pawn, instance.traitDef);
        }
        #endregion

        #region 静态访问方法

        /// <summary>
        /// 获取管理器实例
        /// </summary>
        public static GameComponent_HediffExtension GetManager()
        {
            // SpawnSetup 可能早于 FinalizeInit，不能复用上一局的静态引用。
            return Current.Game?.GetComponent<GameComponent_HediffExtension>();
        }

        /// <summary>
        /// 注册角色（特性添加时调用）
        /// 修复说明：增加traitDef参数用于精确更新，避免无差别清理其他特性的实例
        /// </summary>
        public static void RegisterPawn(Pawn pawn, TraitDef traitDef = null)
        {
            if (Current.ProgramState != ProgramState.Playing || pawn?.story?.traits == null) return;

            var manager = GetManager();

            // 处理健康状态
            if (manager != null)
            {
                // 通过管理器处理（传入traitDef实现精确更新）
                manager.UpdatePawn(pawn, traitDef);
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
                LogUtil.Error($"NotifyKill error: {ex}");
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
                    catch (Exception ex) { LogUtil.Error($"OnPawnDeath error: {ex}"); }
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
