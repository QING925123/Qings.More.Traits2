using System.Collections.Generic;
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
    /// ============================================================
    /// 性能
    /// ============================================================
    /// Thought_Situational 由原版 ThoughtHandler 节流重算（约每 150 ticks），
    /// 每次判定遍历一遍「地图上已生成的自由殖民者」（通常个位数到几十人），
    /// 每人做一次特性列表引用比较，不分配托管内存。
    /// 即便 50 人也只是一次 50 元素的线性扫描，可以接受。
    ///
    /// 注意：这里刻意**不**做跨帧缓存。缓存要么引入过期问题
    /// （有人加入/死亡后不同步），要么需要挂 GameComponent 管理生命周期，
    /// 对这点开销不值得。
    /// </summary>
    public class ThoughtWorker_TraitPeers : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 未生成在地图上的小人（远行队、飞船里、被吞进运输舱）没有「殖民地同伴」概念
            if (p == null || !p.Spawned || p.Map == null)
                return ThoughtState.Inactive;

            ThoughtExtension_TraitPeers ext = def.GetModExtension<ThoughtExtension_TraitPeers>();
            if (ext == null || ext.trait == null || string.IsNullOrEmpty(ext.trait.defName))
                return ThoughtState.Inactive;

            int peers = 0;
            List<Pawn> colonists = p.Map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn other = colonists[i];
                if (other == null)
                    continue;

                if (other == p)
                {
                    if (ext.countSelf && QING_TraitCache.HasTrait(p, ext.trait.defName))
                        peers++;
                    continue;
                }

                if (QING_TraitCache.HasTrait(other, ext.trait.defName))
                    peers++;
            }

            // ── 按门槛决定档位 ──
            // stageThresholds 为空时退化为「至少 1 个同类即第 0 档」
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
