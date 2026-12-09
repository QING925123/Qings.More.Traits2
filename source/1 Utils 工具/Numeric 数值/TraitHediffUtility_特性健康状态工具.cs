using RimWorld;
using System.Collections.Generic;
using System.Linq;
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
            if (pawn == null || trait == null) return;

            var ext = trait.def.GetModExtension<TraitHediffExtension>();
            if (ext == null || ext.hediffApplications == null || ext.hediffApplications.Count == 0)
                return;

            GameComponent_HediffExtension.RegisterPawn(pawn, trait.def);

            // 关键修复：当添加的特性可能影响其他角色的条件检查时（如殖民地特性检测），
            // 需要立即失效殖民地缓存，并触发全量检查，让其他角色能实时更新状态
            // 例如：添加休眠代谢后，殖民地的亢进代谢角色应该立即获得Hypermetabolism状态
            QING_TraitCache.InvalidateColonyCache();
            GameComponent_HediffExtension.TriggerFullHediffCheck();
        }

        /// <summary>
        /// 当特性被移除时调用
        /// 从新框架的健康状态管理器中注销
        /// </summary>
        public static void OnTraitRemoved(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;

            var ext = trait.def.GetModExtension<TraitHediffExtension>();
            bool hasHediffExtension = ext != null && ext.hediffApplications != null && ext.hediffApplications.Count > 0;

            if (hasHediffExtension)
            {
                ResetAppliedOnceForTrait(pawn, trait.def);
                ForceRemoveHediffsByConfig(pawn, ext.hediffApplications, trait.def);
            }

            // 无论是否有 hediffApplications 配置，都执行按来源标记的兜底清理
            // 因为某些共鸣状态可能是通过该特性间接赋予的，sourceTraitDef 会指向该特性
            CleanupHediffsBySourceTrait(pawn, trait.def);

            GameComponent_HediffExtension.UnregisterPawn(pawn, trait.def);

            // 关键修复：当移除的特性可能影响其他角色的条件检查时，
            // 需要立即失效殖民地缓存，并触发全量检查，让其他角色能实时更新状态
            // 例如：移除亢进代谢后，殖民地的休眠代谢角色应该立即失去Hypermetabolism状态
            QING_TraitCache.InvalidateColonyCache();
            GameComponent_HediffExtension.TriggerFullHediffCheck();

            // 二次兜底清理：TriggerFullHediffCheck 过程中可能意外把某些状态加回来，
            // 或者其他角色的检查产生了新的边缘状态，这里再次按来源标记扫描确保彻底清理
            CleanupHediffsBySourceTrait(pawn, trait.def);
        }

        /// <summary>
        /// 重置指定特性对应的RuntimeInstance的applyOnce记录
        /// 确保特性被移除后重新添加时，applyOnce配置的Hediff可以再次被赋予
        /// </summary>
        private static void ResetAppliedOnceForTrait(Pawn pawn, TraitDef traitDef)
        {
            if (pawn == null || traitDef == null) return;

            var manager = GameComponent_HediffExtension.GetManager();
            if (manager == null || manager.RuntimeInstances == null) return;

            // 查找该Pawn+特性对应的RuntimeInstance
            var matchingInstances = manager.RuntimeInstances.Where(ri => ri?.pawn == pawn && ri.traitDef == traitDef);
            foreach (var inst in matchingInstances)
            {
                inst?.ResetAppliedOnceRecords();
            }
        }

        /// <summary>
        /// 强制移除指定配置的健康状态
        /// 不依赖于运行时实例或 HediffComp_TraitSource
        /// 修复：增加 sourceTraitDef 参数，结合按来源标记的兜底清理，
        ///       确保通过特性共鸣获得的状态在特性移除时被彻底清理
        /// </summary>
        private static void ForceRemoveHediffsByConfig(Pawn pawn, List<HediffApplicationConfig> configs, TraitDef sourceTraitDef = null)
        {
            if (pawn?.health?.hediffSet == null || configs == null) return;

            // 收集所有需要移除的健康状态定义
            var hediffDefsToRemove = configs
                .Where(c => c?.hediffDef != null)
                .Select(c => c.hediffDef)
                .ToHashSet();

            // 收集所有需要移除的健康状态
            var hediffsToRemove = new List<Hediff>();
            foreach (var hediff in pawn.health.hediffSet.hediffs)
            {
                // 1. 按 hediffDef 匹配（原有逻辑）
                if (hediffDefsToRemove.Contains(hediff.def))
                {
                    hediffsToRemove.Add(hediff);
                    continue;
                }

                // 2. 按来源标记兜底匹配（新增逻辑）
                // 如果 sourceTraitDef 有值，检查该 hediff 是否是通过这个特性赋予的
                if (sourceTraitDef != null)
                {
                    var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
                    if (sourceComp != null && sourceComp.sourceTraitDef == sourceTraitDef)
                    {
                        hediffsToRemove.Add(hediff);
                    }
                }
            }

            // 移除所有匹配的健康状态
            foreach (var hediff in hediffsToRemove)
            {
                pawn.health.RemoveHediff(hediff);
            }

            if (Qing_Mod.Settings.ShowDebugLog && hediffsToRemove.Count > 0)
            {
                LogUtil.Message($"[HediffExtension] 强制移除了 {pawn.LabelShort} 的 {hediffsToRemove.Count} 个健康状态" +
                              (sourceTraitDef != null ? $"（含来源特性:{sourceTraitDef.defName}兜底清理）" : ""));
            }
        }

        /// <summary>
        /// 按来源标记清理所有由指定特性赋予的健康状态
        /// 核心修复：解决移除本体特性时，共鸣获得的状态未被清理的问题
        /// 原理：所有通过 TraitHediffExtension 赋予的 Hediff 都会附加 HediffComp_TraitSource 组件，
        ///       记录 sourceTraitDef = 来源特性定义，这里按此标记扫描并清理
        /// </summary>
        private static void CleanupHediffsBySourceTrait(Pawn pawn, TraitDef traitDef)
        {
            if (pawn?.health?.hediffSet == null || traitDef == null) return;

            var hediffsToRemove = new List<Hediff>();

            // 扫描 pawn 身上所有 hediff，查找来源标记匹配的
            foreach (var hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediff == null) continue;

                var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp != null && sourceComp.sourceTraitDef == traitDef)
                {
                    hediffsToRemove.Add(hediff);
                }
            }

            // 批量移除匹配的健康状态
            foreach (var hediff in hediffsToRemove)
            {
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
