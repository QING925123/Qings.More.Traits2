using System.Collections.Generic;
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

        // 范围效果可由多个角色共同提供。读档后由各实例重新认领，首个来源供已有接口读取。
        private List<(Pawn pawn, TraitDef trait)> additionalSources;

        internal bool SilencedByField(Pawn target)
        {
            if (!TraitSilence.Owns(sourceTraitDef))
                return false;
            if (TraitSilence.Covers(target))
                return true;
            if (!TraitSilence.Suppresses(sourcePawn, sourceTraitDef))
                return false;
            if (additionalSources != null)
                foreach (var (holder, trait) in additionalSources)
                    if (!TraitSilence.Suppresses(holder, trait) &&
                        (trait == null || holder?.story?.traits?.HasTrait(trait) == true))
                        return false;
            return true;
        }

        internal bool HasActiveSource()
        {
            if (SilencedByField(parent?.pawn))
                return false;
            if (sourceTraitDef == null || sourcePawn?.story?.traits?.HasTrait(sourceTraitDef) == true)
                return true;

            if (additionalSources != null)
                foreach (var (holder, trait) in additionalSources)
                    if (trait == null || holder?.story?.traits?.HasTrait(trait) == true)
                        return true;

            return false;
        }

        internal bool HasSource(Pawn holder, TraitDef trait) =>
            (sourcePawn == holder && sourceTraitDef == trait) ||
            additionalSources?.Contains((holder, trait)) == true;
        internal void AddSource(Pawn holder, TraitDef trait)
        {
            if (sourcePawn == null)
            {
                sourcePawn = holder;
                sourceTraitDef = trait;
                return;
            }
            if (sourcePawn == holder && sourceTraitDef == trait) return;
            additionalSources ??= [];
            if (!additionalSources.Contains((holder, trait)))
                additionalSources.Add((holder, trait));
        }

        // 仅在成功释放最后一个来源时允许调用方删除 Hediff。
        internal bool ReleaseSource(Pawn holder, TraitDef trait)
        {
            if (sourcePawn != holder || sourceTraitDef != trait)
            {
                additionalSources?.Remove((holder, trait));
                return false;
            }

            if (additionalSources == null || additionalSources.Count == 0) return true;
            int last = additionalSources.Count - 1;
            (sourcePawn, sourceTraitDef) = additionalSources[last];
            additionalSources.RemoveAt(last);
            return false;
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            // 保存时过滤失效引用，保留正在商队或运输容器中的来源。
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                Pawn savedSource = sourcePawn is { Destroyed: false, Dead: false } ? sourcePawn : null;
                Scribe_References.Look(ref savedSource, "sourcePawn");
            }
            else
            {
                Scribe_References.Look(ref sourcePawn, "sourcePawn");
            }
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
