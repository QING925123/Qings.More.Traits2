using RimWorld;
using Verse;
using System;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 灵视技能效果组件属性
    /// </summary>
    public class CompProperties_AbilitySpiritSight : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 揭示半径（格）
        /// </summary>
        public int revealRadius = 3;

        /// <summary>
        /// 是否显示消息
        /// </summary>
        public bool showMessages = true;

        public CompProperties_AbilitySpiritSight()
        {
            this.compClass = typeof(CompAbilityEffect_SpiritSight);
        }
    }

    /// <summary>
    /// 灵视技能效果实现
    /// </summary>
    public class CompAbilityEffect_SpiritSight : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilitySpiritSight Props => (CompProperties_AbilitySpiritSight)this.props;

        /// <summary>
        /// 临时格子列表
        /// </summary>
        private readonly List<IntVec3> tmpCells = [];

        /// <summary>
        /// 获取受影响的格子列表
        /// </summary>
        private List<IntVec3> AffectedCells(LocalTargetInfo target)
        {
            tmpCells.Clear();
            IntVec3 center = target.Cell;
            int radius = Props.revealRadius;

            // 计算受影响的区域
            CellRect area = CellRect.CenteredOn(center, radius * 2 + 1, radius * 2 + 1);

            // 遍历区域内的所有格子
            foreach (IntVec3 cell in area.Cells)
            {
                if (cell.InBounds(this.parent.pawn.Map))
                {
                    tmpCells.Add(cell);
                }
            }

            return tmpCells;
        }

        /// <summary>
        /// 绘制效果预览
        /// </summary>
        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            GenDraw.DrawFieldEdges(AffectedCells(target), 2900);
        }

        /// <summary>
        /// 获取施法前动作
        /// </summary>
        public override IEnumerable<PreCastAction> GetPreCastActions()
        {
            yield return new PreCastAction
            {
                action = delegate
                {
                    // 添加持续的特效
                    this.parent.AddEffecterToMaintain(
                        EffecterDefOf.Skip_Exit.Spawn(this.parent.pawn.Position, this.parent.pawn.Map, 1f),
                        this.parent.pawn.Position,
                        60,
                        null
                    );
                }
            };
        }

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
                return false;

            Pawn caster = this.parent.pawn;

            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_SpiritSight_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (caster.Map == null)
            {
                if (throwMessages)
                    Messages.Message("QING_SpiritSight_NoMap".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (!target.Cell.InBounds(caster.Map))
            {
                if (throwMessages)
                    Messages.Message("QING_SpiritSight_InvalidLocation".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 应用技能效果
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            IntVec3 targetCell = target.Cell;

            if (caster == null || caster.Map == null)
                return;

            // 清除目标区域的迷雾
            RevealFogInRadius(caster.Map, targetCell, Props.revealRadius);

            // 显示成功消息
            if (Props.showMessages && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_SpiritSight_Success".Translate(caster.LabelShort),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            // 播放灵视特效
            MoteMaker.ThrowText(targetCell.ToVector3Shifted(), caster.Map, "QING_SpiritSight_Mote".Translate(), 3f);
        }

        /// <summary>
        /// 清除指定半径内的迷雾
        /// </summary>
        private void RevealFogInRadius(Map map, IntVec3 center, int radius)
        {
            if (map == null)
                return;

            // 计算要清除的区域
            CellRect area = CellRect.CenteredOn(center, radius * 2 + 1, radius * 2 + 1);

            // 遍历区域内的所有格子，检查并清除迷雾
            foreach (IntVec3 cell in area.Cells)
            {
                if (cell.InBounds(map))
                {
                    // 检查该格子是否在迷雾中
                    if (cell.Fogged(map))
                    {
                        // 直接使用FloodFillerFog.FloodUnfog方法
                        // 这个方法会清除指定位置的迷雾
                        Verse.FloodFillerFog.FloodUnfog(cell, map);
                    }
                }
            }
        }
    }
}
