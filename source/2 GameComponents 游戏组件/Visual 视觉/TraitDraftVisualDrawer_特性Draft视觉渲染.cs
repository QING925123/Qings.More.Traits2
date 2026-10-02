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
            foreach (var pawn in this.map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn == null || pawn.Dead || !pawn.Spawned)
                    continue;

                // 检查是否有特性征召视觉效果组件
                var visualHediffs = pawn.health.hediffSet.hediffs.FindAll(h =>
                    h.TryGetComp<HediffComp_TraitDraftVisualEffect>() != null
                );

                foreach (var hediff in visualHediffs)
                {
                    var visualComp = hediff.TryGetComp<HediffComp_TraitDraftVisualEffect>();
                    if (visualComp != null)
                    {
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
