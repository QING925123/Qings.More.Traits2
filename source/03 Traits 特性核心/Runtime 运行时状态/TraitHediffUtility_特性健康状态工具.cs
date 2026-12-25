using RimWorld;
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
            GameComponent_HediffExtension.RemoveTraitEffects(pawn, trait.def);

            using (PerfMonitor.Measure(PerfModule.RemoveNotify))
                GameComponent_HediffExtension.NotifyTraitChanged(pawn, trait.def, false);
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
