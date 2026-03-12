using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 健康状态来源标记组件
    /// 用于追踪健康状态是由哪个角色的特性产生的
    /// 共享组件：新旧框架共同使用
    /// </summary>
    public class HediffComp_TraitSource : HediffComp
    {
        /// <summary>
        /// 产生此健康状态的源角色
        /// </summary>
        public Pawn sourcePawn;

        /// <summary>
        /// 源特性定义（可选，用于更精确的追踪）
        /// </summary>
        public TraitDef sourceTraitDef;

        public override void CompExposeData()
        {
            base.CompExposeData();
            
            // 保存前检查引用的有效性
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // 只保存仍然有效的 Pawn 引用
                if (sourcePawn == null || sourcePawn.Destroyed || sourcePawn.Dead || sourcePawn.Map == null)
                {
                    // 如果引用无效，不保存
                    sourcePawn = null;
                }
            }
            
            Scribe_References.Look(ref sourcePawn, "sourcePawn");
            Scribe_Defs.Look(ref sourceTraitDef, "sourceTraitDef");
        }

        public override string CompDebugString()
        {
            return $"Source: {sourcePawn?.LabelShort ?? "null"} (Trait: {sourceTraitDef?.defName ?? "null"})";
        }
    }

    /// <summary>
    /// 健康状态来源组件属性（用于XML配置）
    /// </summary>
    public class HediffCompProperties_TraitSource : HediffCompProperties
    {
        public HediffCompProperties_TraitSource()
        {
            compClass = typeof(HediffComp_TraitSource);
        }
    }
}
