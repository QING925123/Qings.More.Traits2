using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性征召视觉效果绘制管理器
    /// 负责绘制所有特性在征召状态下的范围圈
    /// </summary>
    public class TraitDraftVisualDrawer(Map map) : MapComponent(map)
    {
        private readonly List<HediffComp_TraitDraftVisualEffect> active = [];

        internal void Register(HediffComp_TraitDraftVisualEffect effect)
        {
            if (!active.Contains(effect)) active.Add(effect);
        }

        internal void Unregister(HediffComp_TraitDraftVisualEffect effect) => active.Remove(effect);

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            if (active.Count == 0 || map != Find.CurrentMap) return;

            for (int i = active.Count - 1; i >= 0; i--)
            {
                var effect = active[i];
                Pawn holder = effect.Pawn;
                if (holder == null || holder.Dead || holder.Map != map)
                {
                    active.RemoveAt(i);
                    continue;
                }

                if (holder.IsFreeColonist) effect.DrawRadiusRing();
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
