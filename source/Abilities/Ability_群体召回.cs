using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 群体召回技能效果组件属性
    /// </summary>
    public class CompProperties_AbilityMassRecall : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 召回半径（格）
        /// </summary>
        public float recallRadius = 4.5f;

        /// <summary>
        /// 召回后散布在施法者周围的范围（格）
        /// </summary>
        public float spawnRadius = 3f;

        /// <summary>
        /// 是否显示消息
        /// </summary>
        public bool showMessages = true;

        /// <summary>
        /// 是否显示范围
        /// </summary>
        public bool showRadius = true;

        public CompProperties_AbilityMassRecall()
        {
            this.compClass = typeof(CompAbilityEffect_MassRecall);
        }
    }

    /// <summary>
    /// 群体召回技能效果实现
    /// </summary>
    public class CompAbilityEffect_MassRecall : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilityMassRecall Props => (CompProperties_AbilityMassRecall)this.props;

        /// <summary>
        /// 绘制范围指示器
        /// </summary>
        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            base.DrawEffectPreview(target);

            if (Props.showRadius && target.Cell.IsValid)
            {
                GenDraw.DrawRadiusRing(target.Cell, Props.recallRadius);
            }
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
                    Messages.Message("QING_MassRecall_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (caster.Map == null)
            {
                if (throwMessages)
                    Messages.Message("QING_MassRecall_NoMap".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (!target.Cell.InBounds(caster.Map))
            {
                if (throwMessages)
                    Messages.Message("QING_MassRecall_InvalidTarget".Translate(), MessageTypeDefOf.RejectInput);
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
            if (caster == null || caster.Map == null || !target.Cell.InBounds(caster.Map))
                return;

            Map map = caster.Map;

            // 1. 获取目标区域内的所有殖民者
            List<Pawn> colonistsToRecall = GetColonistsInRadius(target.Cell, map);

            if (colonistsToRecall.Count == 0)
            {
                if (Props.showMessages && caster.IsColonistPlayerControlled)
                {
                    Messages.Message(
                        "QING_MassRecall_NoTargets".Translate(),
                        caster,
                        MessageTypeDefOf.RejectInput
                    );
                }
                return;
            }

            // 2. 获取施法者周围可用的传送位置
            List<IntVec3> availablePositions = GetAvailableSpawnPositions(caster.Position, map);

            if (availablePositions.Count == 0)
            {
                if (Props.showMessages && caster.IsColonistPlayerControlled)
                {
                    Messages.Message(
                        "QING_MassRecall_NoSpace".Translate(),
                        caster,
                        MessageTypeDefOf.RejectInput
                    );
                }
                return;
            }

            // 3. 传送所有殖民者
            int recalledCount = 0;
            foreach (Pawn colonist in colonistsToRecall)
            {
                if (availablePositions.Count == 0)
                    break;

                // 使用联机兼容的确定性随机选择，确保联机同步
                IntVec3 spawnPos = MPSafeRandom.SelectFromList(availablePositions, parent.pawn, "RecallSpawnPos");
                availablePositions.Remove(spawnPos);

                TeleportPawn(colonist, spawnPos, map);
                recalledCount++;

                // 显示传送特效
                if (colonist.Spawned)
                {
                    FleckMaker.ThrowSmoke(colonist.DrawPos, map, 1.5f);
                    FleckMaker.ThrowLightningGlow(colonist.DrawPos, map, 1.0f);
                }
            }

            // 4. 显示成功消息
            if (Props.showMessages && caster.IsColonistPlayerControlled && recalledCount > 0)
            {
                Messages.Message(
                    "QING_MassRecall_Success".Translate(
                        caster.LabelShort,
                        recalledCount
                    ),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            // 5. 添加施法者特效
            if (caster.Spawned)
            {
                for (int i = 0; i < 5; i++)
                {
                    Vector3 pos = caster.DrawPos + new Vector3(
                        Rand.Range(-1f, 1f),
                        0,
                        Rand.Range(-1f, 1f)
                    );
                    FleckMaker.ThrowLightningGlow(pos, map, 1.5f);
                }
            }
        }

        /// <summary>
        /// 获取目标区域内的所有殖民者
        /// </summary>
        private List<Pawn> GetColonistsInRadius(IntVec3 center, Map map)
        {
            return [.. map.mapPawns.AllPawnsSpawned
                .Where(p => p != this.parent.pawn &&
                       p.Position.DistanceTo(center) <= Props.recallRadius &&
                       p.Faction == Faction.OfPlayer &&
                       !p.Dead &&
                       p.Spawned)];
        }

        /// <summary>
        /// 获取施法者周围可用的传送位置
        /// </summary>
        private List<IntVec3> GetAvailableSpawnPositions(IntVec3 center, Map map)
        {
            return [.. GenRadial.RadialCellsAround(center, Props.spawnRadius, false)
                .Where(cell => cell.InBounds(map) &&
                       !cell.Impassable(map) &&
                       cell.WalkableBy(map, this.parent.pawn) &&
                       !cell.Fogged(map))];
        }

        /// <summary>
        /// 传送单位到指定位置
        /// </summary>
        private void TeleportPawn(Pawn pawn, IntVec3 targetPos, Map map)
        {
            if (pawn == null || pawn.Map == null)
                return;

            // 如果在同一地图，直接传送
            if (pawn.Map == map)
            {
                pawn.Position = targetPos;
            }
            // 如果在不同地图，需要特殊处理（虽然本技能不支持跨地图）
            else
            {
                pawn.teleporting = true;
                pawn.ExitMap(false, Rot4.Invalid);
                pawn.teleporting = false;
                GenSpawn.Spawn(pawn, targetPos, map);
            }

            // 通知单位已传送
            pawn.Notify_Teleported(false, true);

            // 传送后显示特效
            if (pawn.Spawned)
            {
                FleckMaker.ThrowSmoke(pawn.DrawPos, map, 1.5f);
                FleckMaker.ThrowLightningGlow(pawn.DrawPos, map, 1.0f);
            }
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_MassRecall_Tooltip".Translate(
                Props.recallRadius.ToString("F1"),
                Props.spawnRadius.ToString("F0")
            );
        }
    }
}
