using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性健康状态工具类（新框架）
    /// 负责特性添加/移除时的注册/注销逻辑
    /// 持续的条件检查由 GameComponent_HediffExtension 处理
    /// </summary>
    internal static class TraitHediffUtility
    {
        /// <summary>
        /// 当特性被添加时调用
        /// 将角色注册到新框架的健康状态管理器
        /// 修复说明：必须传递trait.def给RegisterPawn，实现精确更新避免误清理其他特性的实例
        /// </summary>
        public static void OnTraitAdded(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait?.def == null) return;
            var ext = trait.def.GetModExtension<TraitHediffExtension>();
            SyncTraitAdded(pawn, trait, ext?.hediffApplications is { Count: > 0 });
        }

        // 事件路径复用路由表已经判定的状态标记。无状态特性仍需同步其他角色的依赖。
        internal static void SyncTraitAdded(Pawn pawn, Trait trait, bool register)
        {
            PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.InvalidateMoodTraits(pawn);

            MapTraitCache.Invalidate(pawn.Map);
            QING_TraitCache.InvalidateColonyTrait(trait.def.defName);
            if (register)
                GameComponent_HediffExtension.RegisterPawn(pawn, trait.def);

            // 无自身状态的特性也可能被其他角色的殖民地条件引用。
            GameComponent_HediffExtension.NotifyTraitChanged(pawn, trait.def, register);
        }

        /// <summary>
        /// 当特性被移除时调用
        /// 从新框架的健康状态管理器中注销
        /// </summary>
        public static void OnTraitRemoved(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;
            PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.InvalidateMoodTraits(pawn);

            MapTraitCache.Invalidate(pawn.Map);
            QING_TraitCache.InvalidateColonyTrait(trait.def.defName);
            // 实例按实际来源释放范围状态。缺少运行实例的旧存档仍需清理自身状态。
            bool registered = false;
            if (GameComponent_HediffExtension.TryGetInstancesForPawn(pawn, out var instances))
            {
                // 使用 HashSet 的值类型枚举器，退出枚举后再注销，避免捕获 trait 的闭包。
                foreach (var instance in instances)
                {
                    if (instance.traitDef != trait.def) continue;
                    registered = true;
                    break;
                }
            }
            if (registered)
            {
                using var removal = PerfMonitor.Measure(PerfModule.RemoveRegistered);
                GameComponent_HediffExtension.UnregisterPawn(pawn, trait.def);
            }
            else
            {
                using var cleanup = PerfMonitor.Measure(PerfModule.RemoveFallback);
                CleanupHediffsBySourceTrait(pawn, trait.def);
            }

            using (PerfMonitor.Measure(PerfModule.RemoveNotify))
                GameComponent_HediffExtension.NotifyTraitChanged(pawn, trait.def, false);
        }

        /// <summary>
        /// 按来源标记清理所有由指定特性赋予的健康状态
        /// 核心修复：解决移除本体特性时，共鸣获得的状态未被清理的问题
        /// 原理：所有通过 TraitHediffExtension 赋予的 Hediff 都会附加 HediffComp_TraitSource 组件，
        ///       记录 sourceTraitDef = 来源特性定义，这里按此标记扫描并清理
        /// </summary>
        internal static void CleanupHediffsBySourceTrait(Pawn pawn, TraitDef traitDef)
        {
            if (pawn?.health?.hediffSet == null || traitDef == null) return;

            var configs = traitDef.GetModExtension<TraitHediffExtension>()?.hediffApplications;
            List<Hediff> hediffsToRemove = null;

            // 扫描 pawn 身上所有 hediff，查找来源标记匹配的
            foreach (var hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediff == null) continue;

                var source = TraitHediffRuntimeInstance.FindTraitSource(hediff);
                if (source == null || !source.HasSource(pawn, traitDef))
                    continue;

                HediffApplicationConfig config = null;
                if (configs != null)
                {
                    foreach (var candidate in configs)
                    {
                        if (candidate?.hediffDef != hediff.def) continue;
                        config = candidate;
                        break;
                    }
                }
                if (config?.IsRadiusEffect == true) continue;
                if (source.ReleaseSource(pawn, traitDef))
                    (hediffsToRemove ??= []).Add(hediff);
            }

            if (hediffsToRemove == null) return;
            foreach (var hediff in hediffsToRemove)
            {
                using (PerfMonitor.MeasureRemoval(hediff.def.defName, pawn))
                    pawn.health.RemoveHediff(hediff);
            }

            if (Qing_Mod.Settings.ShowDebugLog && hediffsToRemove.Count > 0)
            {
                LogUtil.Message($"[HediffExtension] 来源标记兜底清理：移除了 {pawn.LabelShort} 身上 {hediffsToRemove.Count} 个" +
                              $"来自特性[{traitDef.defName}]的健康状态");
            }
        }

        /// <summary>
        /// 检查特性是否有健康状态扩展配置
        /// </summary>
        public static bool HasHediffExtension(TraitDef traitDef)
        {
            if (traitDef == null) return false;
            var ext = traitDef.GetModExtension<TraitHediffExtension>();
            return ext != null && ext.hediffApplications != null && ext.hediffApplications.Count > 0;
        }
    }
}
