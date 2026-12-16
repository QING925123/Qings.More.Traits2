using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性征召视觉效果绘制管理器
    /// 负责绘制所有特性在征召状态下的范围圈
    /// </summary>
    public class TraitDraftVisualDrawer(Map map) : MapComponent(map)
    {

        /// <summary>
        /// 每帧调用，绘制范围圈
        /// </summary>
        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();

            // 只在当前地图绘制
            if (this.map != Find.CurrentMap)
                return;

            // 遍历地图上所有殖民者（特性拥有者）
            // 性能优化：原来的 FindAll + lambda 每帧每个殖民者都会分配 List 与委托，
            // 改为单次 for 循环直接处理，零分配（组件无视觉 Hediff 时 TryGetComp 为 O(1)）
            var colonists = this.map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                var pawn = colonists[i];
                if (pawn == null || pawn.Dead || !pawn.Spawned)
                    continue;

                var hediffs = pawn.health.hediffSet.hediffs;
                for (int j = 0; j < hediffs.Count; j++)
                {
                    var hediff = hediffs[j];
                    if (hediff == null)
                        continue;

                    var visualComp = hediff.TryGetComp<HediffComp_TraitDraftVisualEffect>();
                    if (visualComp == null)
                        continue;

                    // 只在特性拥有者身上绘制范围圈
                    // 通过检查这个 Hediff 是否有 TraitSource 组件且 sourcePawn 为 null 或指向自己
                    // 来确保这是特性拥有者自己的 Hediff，而不是被影响盟友身上的 Hediff
                    var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
                    if (sourceComp == null || sourceComp.sourcePawn == null || sourceComp.sourcePawn == pawn)
                    {
                        visualComp.DrawRadiusRing();
                    }
                }
            }
        }

        /// <summary>
        /// 获取或创建地图组件
        /// </summary>
        public static TraitDraftVisualDrawer GetOrCreate(Map map)
        {
            if (map == null)
                return null;

            var component = map.GetComponent<TraitDraftVisualDrawer>();
            if (component == null)
            {
                component = new TraitDraftVisualDrawer(map);
                map.components.Add(component);
            }
            return component;
        }
    }
}
