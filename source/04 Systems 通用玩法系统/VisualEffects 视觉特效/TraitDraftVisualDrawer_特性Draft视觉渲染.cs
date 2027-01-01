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

        // 复用已有地图视觉组件作为时钟，避免为临时技能动画新增存档组件。
        // 只有显式启用持续图形、中断或余韵的技能才创建队列。征召光圈仍独立按帧绘制。
        internal AbilityFxLifecycle AbilityEffects { get; private set; }

        internal AbilityFxLifecycle EnsureAbilityEffects() => AbilityEffects ??= new AbilityFxLifecycle(map);

        public override void MapComponentTick() => AbilityEffects?.Tick();

        public override void MapRemoved()
        {
            AbilityEffects?.StopAnimations();
            AbilityEffects = null;
            AbilityFxMaterials.Clear();
        }

        internal void Register(HediffComp_TraitDraftVisualEffect effect)
        {
            if (!active.Contains(effect)) active.Add(effect);
        }

        internal void Unregister(HediffComp_TraitDraftVisualEffect effect) => active.Remove(effect);

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();
            AbilityEffects?.Draw();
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
