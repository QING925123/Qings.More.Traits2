using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性征召视觉效果组件实现类
    /// 在征召状态下绘制范围圈和连接线
    /// </summary>
    public class HediffComp_TraitDraftVisualEffect : HediffComp
    {
        public HediffCompProperties_TraitDraftVisualEffect Props => (HediffCompProperties_TraitDraftVisualEffect)this.props;

        // 存储每个受影响目标的连接线
        private readonly Dictionary<Pawn, Mote> connectionMotes = [];

        private TraitDraftVisualDrawer drawer;
        private bool active;

        internal void Activate()
        {
            active = true;
            var current = TraitDraftVisualDrawer.GetOrCreate(Pawn?.Map);
            if (drawer == current) return;
            drawer?.Unregister(this);
            drawer = current;
            drawer?.Register(this);
        }

        internal void Deactivate()
        {
            active = false;
            drawer?.Unregister(this);
            drawer = null;
            CleanupMotes();
        }

        public override void Notify_Spawned()
        {
            base.Notify_Spawned();
            if (active)
            {
                drawer?.Unregister(this);
                drawer = null;
                Activate();
            }
        }
        /// <summary>
        /// 每tick更新，维护连接线特效
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (!active) return;
            if (this.Pawn == null || this.Pawn.Dead || !this.Pawn.Spawned)
            {
                CleanupMotes();
                return;
            }

            // 检查是否仅在征召时显示
            if (this.Props.onlyWhenDrafted && !this.Pawn.Drafted)
            {
                CleanupMotes();
                return;
            }

            if (this.Pawn.IsHashIntervalTick(10))
            {
                MaintainConnectionMotes();
                return;
            }

            // 目标集合低频刷新，已生成的 Mote 每刻续期。
            foreach (var (target, mote) in connectionMotes)
                if (mote != null && !mote.Destroyed && !target.Dead &&
                    target.Spawned && target.Map == Pawn.Map)
                    mote.Maintain();
        }

        /// <summary>
        /// 绘制范围圈（在征召状态下）
        /// </summary>
        public void DrawRadiusRing()
        {
            if (this.Pawn == null || this.Pawn.Map == null || this.Pawn.Dead || !this.Pawn.Spawned)
                return;

            // 检查是否仅在征召时显示
            if (this.Props.onlyWhenDrafted && !this.Pawn.Drafted)
                return;

            // 检查是否配置了效果半径
            if (this.Props.effectRadius <= 0f)
                return;

            // 绘制范围圈
            GenDraw.DrawRadiusRing(this.Pawn.Position, this.Props.effectRadius, this.Props.radiusColor);
        }

        // 复用缓冲，避免刷新时反复分配 List（组件实例与 pawn 一一对应，数量有限）
        private readonly List<Pawn> affectedTargetsBuffer = [];
        private readonly List<Pawn> targetsToRemoveBuffer = [];
        private readonly HashSet<Pawn> affectedSetBuffer = [];

        /// <summary>
        /// 维护连接线特效（参考痛楚嫁接的实现）
        /// </summary>
        private void MaintainConnectionMotes()
        {
            using var sample = PerfMonitor.Measure(PerfModule.AuraConnections);
            if (this.Pawn == null || this.Pawn.Map == null)
            {
                CleanupMotes();
                return;
            }

            // 检查是否需要绘制连接线
            if (ThingDefOf.Mote_PsychicLinkLine == null || !ShouldDrawConnectionLines())
            {
                CleanupMotes();
                return;
            }

            // 获取所有受影响的目标（写入复用缓冲）
            List<Pawn> affectedTargets = GetAffectedTargets();

            // 清理不再受影响的目标的连接线
            // 优化：复用的 HashSet 做成员判定，避免对 List/字典的线性 Contains（O(N²)）
            affectedSetBuffer.Clear();
            for (int i = 0; i < affectedTargets.Count; i++)
            {
                affectedSetBuffer.Add(affectedTargets[i]);
            }
            targetsToRemoveBuffer.Clear();
            foreach (var kvp in connectionMotes)
            {
                if (!affectedSetBuffer.Contains(kvp.Key))
                {
                    targetsToRemoveBuffer.Add(kvp.Key);
                }
            }

            for (int i = 0; i < targetsToRemoveBuffer.Count; i++)
            {
                RemoveConnectionMote(targetsToRemoveBuffer[i]);
            }

            // 为每个受影响的目标维护连接线
            for (int i = 0; i < affectedTargets.Count; i++)
            {
                var target = affectedTargets[i];
                if (target == null || target.Dead || !target.Spawned)
                    continue;

                MaintainSingleConnectionMote(target);
            }
        }

        /// <summary>
        /// 维护单个目标的连接线
        /// </summary>
        private void MaintainSingleConnectionMote(Pawn target)
        {
            if (!connectionMotes.TryGetValue(target, out Mote mote) || mote == null || mote.Destroyed)
            {
                // 创建新的连接线
                CreateConnectionMote(target);
            }
            else
            {
                // 维持现有特效（参考痛楚嫁接的实现）
                mote.Maintain();
            }
        }

        /// <summary>
        /// 移除指定目标的连接线
        /// </summary>
        private void RemoveConnectionMote(Pawn target)
        {
            if (connectionMotes.TryGetValue(target, out Mote mote))
            {
                if (mote != null && !mote.Destroyed)
                {
                    mote.Destroy();
                }
                connectionMotes.Remove(target);
            }
        }

        /// <summary>
        /// 检查是否应该绘制连接线
        /// </summary>
        private bool ShouldDrawConnectionLines()
        {
            // 必须配置了效果半径才绘制连接线（范围效果）
            if (this.Props.effectRadius <= 0f)
                return false;

            // 必须显式配置绘制连接线
            if (!this.Props.drawConnectionLines)
                return false;

            // 如果配置了影响任何人，则绘制连接线
            if (this.Props.affectEveryone)
                return true;

            // 如果配置了影响盟友，则绘制连接线
            if (this.Props.affectAllies)
                return true;

            // 如果配置了影响敌人，则绘制连接线
            if (this.Props.affectEnemies)
                return true;

            return false;
        }

        /// <summary>
        /// 获取所有受影响的目标
        /// </summary>
        private List<Pawn> GetAffectedTargets()
        {
            List<Pawn> targets = affectedTargetsBuffer;
            targets.Clear();

            if (this.Pawn.Map == null)
                return targets;

            float radius = this.Props.effectRadius > 0f ? this.Props.effectRadius : 999f;

            Map map = Pawn.Map;
            var candidates = Props.affectEveryone || Props.affectAnimals
                ? map.mapPawns.AllPawnsSpawned
                : MapTraitCache.NonAnimals(map);
            for (int i = 0; i < candidates.Count; i++)
            {
                Pawn pawn = candidates[i];
                if (pawn == this.Pawn)
                    continue;

                if (pawn.Dead || !pawn.Spawned || pawn.Map != map)
                    continue;

                // 检查是否在范围内
                if (this.Props.effectRadius > 0f && !this.Pawn.Position.InHorDistOf(pawn.Position, radius))
                    continue;

                // 检查是否满足影响条件
                if (IsAffectedTarget(pawn))
                {
                    targets.Add(pawn);
                }
            }

            return targets;
        }

        /// <summary>
        /// 检查目标是否受影响
        /// </summary>
        private bool IsAffectedTarget(Pawn target)
        {
            // 如果配置了影响所有人，则所有目标都受影响
            if (this.Props.affectEveryone)
                return true;

            // 检查是否是动物
            bool isAnimal = target.RaceProps.Animal;

            // 如果是动物，检查是否配置了影响动物
            if (isAnimal)
            {
                return this.Props.affectAnimals;
            }

            // 如果配置了影响盟友
            if (this.Props.affectAllies)
            {
                // 检查是否是盟友（同一派系或非敌对）
                if (target.Faction == this.Pawn.Faction)
                    return true;

                // 同时接受盟友和敌人时，任一敌对结果都能命中。
                if (this.Pawn.Faction != null &&
                    (this.Props.affectEnemies || !target.HostileTo(this.Pawn.Faction)))
                    return true;
            }

            // 如果配置了影响敌人
            if (this.Props.affectEnemies)
            {
                if (this.Pawn.Faction != null && target.HostileTo(this.Pawn.Faction))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 创建连接线特效
        /// </summary>
        private void CreateConnectionMote(Pawn target)
        {
            try
            {
                // 【DLC 守卫】Mote_PsychicLinkLine 是【皇权 DLC】专属 Def
                // （Data\Royalty\Defs\Effects\Mote_Visual.xml:44）。
                // 未加载皇权时 ThingDefOf.Mote_PsychicLinkLine 为 null，
                // MoteMaker.MakeInteractionOverlay 内部直接 ThingMaker.MakeThing(moteDef)，
                // 传 null 必抛空引用。这里前置拦截：没皇权就不画线，效果本体照常。
                if (ThingDefOf.Mote_PsychicLinkLine == null)
                {
                    return;
                }

                // 使用原版的灵能连接线特效（参考痛楚嫁接的实现）
                Mote mote = MoteMaker.MakeInteractionOverlay(
                    ThingDefOf.Mote_PsychicLinkLine,
                    this.Pawn,
                    target
                );

                if (mote != null)
                {
                    mote.Maintain();
                    connectionMotes[target] = mote;
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"创建特性征召连接线失败: {ex}");
            }
        }

        /// <summary>
        /// 清理所有连接线
        /// </summary>
        private void CleanupMotes()
        {
            foreach (var kvp in connectionMotes)
            {
                if (kvp.Value != null && !kvp.Value.Destroyed)
                {
                    kvp.Value.Destroy();
                }
            }
            connectionMotes.Clear();
        }

        /// <summary>
        /// 当组件被移除时清理资源
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            Deactivate();
        }

        /// <summary>
        /// 保存和加载数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            // 连接线不需要保存，因为它们会在加载后重新创建
        }
    }
}
