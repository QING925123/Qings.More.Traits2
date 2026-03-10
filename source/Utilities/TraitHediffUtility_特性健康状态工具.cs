using RimWorld;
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

            // 从新框架管理器中注销
            GameComponent_HediffExtension.UnregisterPawn(pawn, trait.def);

            if (Qing_Mod.Settings.ShowDebugLog)
                Log.Message($"[HediffExtension] 注销特性健康状态: {pawn.LabelShort} - {trait.def.defName}");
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
