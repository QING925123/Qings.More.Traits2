using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「同类同伴计数」心情判定 worker
    ///
    /// ============================================================
    /// 叙事价值
    /// ============================================================
    /// 原版的「群居」只按人数粗判，管不到「跟我同一种人」。这个 worker 补上：
    /// 矿工越多越来劲、群居本能在没同类时会闷、独狼类在同类扎堆时会烦。
    ///
    /// 判定来源：ThoughtExtension_TraitPeers.trait / stageThresholds / countSelf。
    ///
    /// 每张地图按特性复用自由殖民者集合，只有实际计入集合的观察者才扣除自身。
    /// </summary>
    public class ThoughtWorker_TraitPeers : ThoughtWorker
    {
        private MapTraitCache.EmptyMap emptyMap;
        private ThoughtExtension_TraitPeers cachedExtension;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (emptyMap.Skip(p?.Map)) return ThoughtState.Inactive;
            using var sample = PerfMonitor.Measure(PerfModule.TraitPeers);
            // 未生成在地图上的小人（远行队、飞船里、被吞进运输舱）没有「殖民地同伴」概念
            if (p == null || !p.Spawned || p.Map == null)
                return ThoughtState.Inactive;

            ThoughtExtension_TraitPeers ext = cachedExtension ??= def.GetModExtension<ThoughtExtension_TraitPeers>();
            if (ext == null || ext.trait == null || string.IsNullOrEmpty(ext.trait.defName))
                return ThoughtState.Inactive;

            int peers = MapTraitCache.CountPeers(p, ext.trait, ext.countSelf);

            // ── 按门槛决定档位 ──
            // stageThresholds 为空时退化为「至少 1 个同类即第 0 档」
            if (peers == 0 && (ext.stageThresholds == null || ext.stageThresholds.Count == 0 || ext.stageThresholds[0] > 0))
            {
                if (ext.countSelf || MapTraitCache.CountPeers(p, ext.trait, true) == 0)
                    emptyMap.Remember(p.Map, MapTraitCache.LastScan(p.Map));
                PerfMonitor.Add(PerfCounter.AbsentTrait);
                return ThoughtState.Inactive;
            }
            int stage = -1;
            if (ext.stageThresholds == null || ext.stageThresholds.Count == 0)
            {
                stage = peers >= 1 ? 0 : -1;
            }
            else
            {
                for (int i = 0; i < ext.stageThresholds.Count; i++)
                {
                    if (peers >= ext.stageThresholds[i])
                        stage = i;
                    else
                        break; // 门槛已升序，后续只会更高
                }
            }

            if (stage < 0)
                return ThoughtState.Inactive;

            // 防御：配置的档数多于 Def 的 stages 条数时，夹到最后一档，避免越界
            if (stage >= def.stages.Count)
                stage = def.stages.Count - 1;

            return ThoughtState.ActiveAtStage(stage);
        }
    }
}
