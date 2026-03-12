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
    public static class TraitHediffUtility
    {
        /// <summary>
        /// 当特性被添加时调用
        /// 将角色注册到新框架的健康状态管理器
        /// </summary>
        public static void OnTraitAdded(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;

            // 检查是否有 TraitHediffExtension 配置
            var ext = trait.def.GetModExtension<TraitHediffExtension>();
            if (ext == null || ext.hediffApplications == null || ext.hediffApplications.Count == 0)
                return;

            // 注册到新框架管理器
            GameComponent_HediffExtension.RegisterPawn(pawn);

            if (Qing_Mod.Settings.ShowDebugLog)
                Log.Message($"[HediffExtension] 注册特性健康状态: {pawn.LabelShort} - {trait.def.defName}");
        }

        /// <summary>
        /// 当特性被移除时调用
        /// 从新框架的健康状态管理器中注销
        /// </summary>
        public static void OnTraitRemoved(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;

            // 检查是否有 TraitHediffExtension 配置
            var ext = trait.def.GetModExtension<TraitHediffExtension>();
            if (ext == null || ext.hediffApplications == null || ext.hediffApplications.Count == 0)
                return;

            // 关键修复：直接根据配置移除健康状态，不依赖于运行时实例
            ForceRemoveHediffsByConfig(pawn, ext.hediffApplications);

            // 从新框架管理器中注销
            GameComponent_HediffExtension.UnregisterPawn(pawn, trait.def);

            if (Qing_Mod.Settings.ShowDebugLog)
                Log.Message($"[HediffExtension] 注销特性健康状态: {pawn.LabelShort} - {trait.def.defName}");
        }

        /// <summary>
        /// 强制移除指定配置的健康状态
        /// 不依赖于运行时实例或 HediffComp_TraitSource
        /// </summary>
        private static void ForceRemoveHediffsByConfig(Pawn pawn, List<HediffApplicationConfig> configs)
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
                if (hediffDefsToRemove.Contains(hediff.def))
                {
                    hediffsToRemove.Add(hediff);
                }
            }

            // 移除所有匹配的健康状态
            foreach (var hediff in hediffsToRemove)
            {
                pawn.health.RemoveHediff(hediff);
            }

            if (Qing_Mod.Settings.ShowDebugLog && hediffsToRemove.Count > 0)
            {
                Log.Message($"[HediffExtension] 强制移除了 {pawn.LabelShort} 的 {hediffsToRemove.Count} 个健康状态");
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
