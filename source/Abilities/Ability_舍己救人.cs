using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 舍己救人技能效果组件属性
    /// </summary>
    public class CompProperties_AbilitySelfSacrifice : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 治疗半径（格）
        /// </summary>
        public float healRadius = 3f;

        /// <summary>
        /// 伤口治疗百分比（0-1）
        /// </summary>
        public float woundHealPercent = 1.0f; // 改为100%治疗

        /// <summary>
        /// 治疗质量（0-1）
        /// </summary>
        public float tendQuality = 0.3f; // 最高30%质量

        /// <summary>
        /// 休息值消耗百分比
        /// </summary>
        public float restCostPercent = 0.5f;

        /// <summary>
        /// 饱食度消耗百分比
        /// </summary>
        public float foodCostPercent = 0.5f;

        /// <summary>
        /// 是否显示消息
        /// </summary>
        public bool showMessages = true;

        /// <summary>
        /// 是否显示范围
        /// </summary>
        public bool showRadius = true;

        public CompProperties_AbilitySelfSacrifice()
        {
            this.compClass = typeof(CompAbilityEffect_SelfSacrifice);
        }
    }

    /// <summary>
    /// 舍己救人技能效果实现
    /// </summary>
    public class CompAbilityEffect_SelfSacrifice : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilitySelfSacrifice Props => (CompProperties_AbilitySelfSacrifice)this.props;

        /// <summary>
        /// 绘制范围指示器
        /// </summary>
        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            base.DrawEffectPreview(target);

            if (Props.showRadius && this.parent.pawn != null && this.parent.pawn.Spawned)
            {
                // 绘制半径3格的圆形范围
                GenDraw.DrawRadiusRing(target.Cell, Props.healRadius);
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

            // 检查施法者是否存活
            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_SelfSacrifice_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查是否有足够的休息值和饱食度
            if (!HasEnoughResources())
            {
                if (throwMessages)
                    Messages.Message("QING_SelfSacrifice_NotEnoughResources".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标位置是否有友方单位需要治疗
            if (!TargetHasInjuredAllies(target))
            {
                if (throwMessages)
                    Messages.Message("QING_SelfSacrifice_NoTargets".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 检查目标位置是否有受伤的友方单位
        /// </summary>
        private bool TargetHasInjuredAllies(LocalTargetInfo target)
        {
            if (this.parent.pawn == null || this.parent.pawn.Map == null)
                return false;

            // 获取目标位置周围的受伤友方
            var injuredAllies = this.parent.pawn.Map.mapPawns.AllPawnsSpawned
                .Where(p => p != this.parent.pawn &&
                       p.Position.DistanceTo(target.Cell) <= Props.healRadius &&
                       p.Faction == this.parent.pawn.Faction && // 只治疗友方
                       !p.Dead &&
                       HasInjuries(p))
                .ToList();

            return injuredAllies.Count > 0;
        }

        /// <summary>
        /// 检查单位是否有伤口
        /// </summary>
        private bool HasInjuries(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
                return false;

            return pawn.health.hediffSet.hediffs
                .Any(h => h is Hediff_Injury injury && injury.TendableNow());
        }

        /// <summary>
        /// 检查是否有足够的资源
        /// </summary>
        private bool HasEnoughResources()
        {
            Pawn caster = this.parent.pawn;

            // 检查休息值
            if (caster.needs?.TryGetNeed(NeedDefOf.Rest) is Need_Rest restNeed && restNeed.CurLevel < Props.restCostPercent)
                return false;

            // 检查饱食度
            if (caster.needs?.TryGetNeed(NeedDefOf.Food) is Need_Food foodNeed && foodNeed.CurLevel < Props.foodCostPercent)
                return false;

            return true;
        }

        /// <summary>
        /// 应用技能效果
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            if (caster == null || caster.Dead)
                return;

            // 1. 消耗施法者资源
            ApplyResourceCost(caster);

            // 2. 治疗目标范围内的受伤角色
            TendWoundsInRadius(caster, target);

            // 3. 显示效果消息
            if (Props.showMessages && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_SelfSacrifice_Applied".Translate(caster.LabelShort),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            // 4. 添加视觉特效（在目标位置）
            if (caster.Spawned && target.Cell.IsValid)
            {
                Map map = caster.Map;

                // 在目标位置显示治疗特效
                FleckMaker.ThrowMetaIcon(target.Cell, map, FleckDefOf.HealingCross);

                // 范围治疗特效
                for (int i = 0; i < 8; i++)
                {
                    Vector3 randomPos = target.Cell.ToVector3Shifted() + new Vector3(
                        Rand.Range(-Props.healRadius, Props.healRadius),
                        0,
                        Rand.Range(-Props.healRadius, Props.healRadius)
                    );
                    FleckMaker.ThrowLightningGlow(randomPos, map, 1.5f);
                }

                // 施法者到目标的连线特效
                if (caster.Position != target.Cell)
                {
                    FleckMaker.ThrowLightningGlow(caster.DrawPos, map, 1.2f);
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 pos = Vector3.Lerp(caster.DrawPos, target.Cell.ToVector3Shifted(), (i + 1) * 0.25f);
                        FleckMaker.ThrowLightningGlow(pos, map, 1.0f);
                    }
                }
            }
        }

        /// <summary>
        /// 应用资源消耗
        /// </summary>
        private void ApplyResourceCost(Pawn caster)
        {
            // 消耗休息值
            if (caster.needs?.TryGetNeed(NeedDefOf.Rest) is Need_Rest restNeed)
            {
                float restCost = restNeed.MaxLevel * Props.restCostPercent;
                restNeed.CurLevel = Mathf.Max(0, restNeed.CurLevel - restCost);
            }

            // 消耗饱食度
            if (caster.needs?.TryGetNeed(NeedDefOf.Food) is Need_Food foodNeed)
            {
                float foodCost = foodNeed.MaxLevel * Props.foodCostPercent;
                foodNeed.CurLevel = Mathf.Max(0, foodNeed.CurLevel - foodCost);
            }

            // 显示消耗消息
            if (Props.showMessages && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_SelfSacrifice_ResourceCost".Translate(
                        (Props.restCostPercent * 100).ToString("F0"),
                        (Props.foodCostPercent * 100).ToString("F0")
                    ),
                    caster,
                    MessageTypeDefOf.NeutralEvent
                );
            }
        }

        /// <summary>
        /// 包扎半径内的受伤角色
        /// </summary>
        private void TendWoundsInRadius(Pawn caster, LocalTargetInfo target)
        {
            if (caster.Map == null || !target.Cell.IsValid)
                return;

            // 获取半径内的所有角色
            List<Pawn> pawnsInRadius = [.. caster.Map.mapPawns.AllPawnsSpawned
                .Where(p => p != caster &&
                       p.Position.DistanceTo(target.Cell) <= Props.healRadius &&
                       p.Faction == caster.Faction && // 只治疗友方
                       !p.Dead)];

            int tendedCount = 0;
            int totalWoundsTended = 0;

            foreach (Pawn targetPawn in pawnsInRadius)
            {
                int woundsTended = TendPawnWounds(targetPawn, caster);
                if (woundsTended > 0)
                {
                    tendedCount++;
                    totalWoundsTended += woundsTended;

                    // 显示单个治疗消息
                    if (Props.showMessages && targetPawn.IsColonistPlayerControlled)
                    {
                        Messages.Message(
                            "QING_SelfSacrifice_PawnTended".Translate(
                                caster.LabelShort,
                                targetPawn.LabelShort,
                                woundsTended
                            ),
                            targetPawn,
                            MessageTypeDefOf.PositiveEvent
                        );
                    }
                }
            }

            // 显示总结消息
            if (Props.showMessages && tendedCount > 0 && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_SelfSacrifice_Summary".Translate(caster.LabelShort, tendedCount, totalWoundsTended),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }
        }

        private int TendPawnWounds(Pawn targetPawn, Pawn caster)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// 包扎角色的伤口 - 使用环世界的包扎系统
        /// </summary>
        private int TendPawnWounds(Pawn pawn)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null)
                return 0;

            int tendedCount = 0;

            // 获取所有可治疗的伤口hediff
            List<Hediff_Injury> wounds = [.. pawn.health.hediffSet.hediffs
                .OfType<Hediff_Injury>()
                .Where(injury => injury.TendableNow())];

            if (wounds.Count == 0)
                return 0;

            // 包扎所有伤口（woundHealPercent = 1.0）
            foreach (Hediff_Injury injury in wounds)
            {
                // 使用Tended方法包扎伤口
                // 第一个参数是包扎质量（限制为30%），第二个参数是最大包扎质量，第三个参数是治疗者身份
                injury.Tended(Props.tendQuality, Props.tendQuality, 1);
                tendedCount++;

                // 添加伤口愈合视觉效果
                if (pawn.Spawned)
                {
                    FleckMaker.ThrowMicroSparks(injury.Part?.Label == null ? pawn.DrawPos : pawn.DrawPos + new Vector3(0, 0, 0.2f), pawn.Map);
                }
            }

            // 如果治疗了伤口，恢复一些血
            if (tendedCount > 0 && pawn.health != null)
            {
                // 恢复少量血（基于治疗质量）
                float healthGain = Mathf.Min(5f * Props.tendQuality, pawn.health.summaryHealth.SummaryHealthPercent * 0.1f);
                if (healthGain > 0.01f)
                {
                    HealthUtility.AdjustSeverity(pawn, HediffDefOf.WoundInfection, -healthGain * 0.1f);
                }
            }

            return tendedCount;
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_SelfSacrifice_Tooltip".Translate(
                Props.healRadius.ToString("F0"),
                (Props.woundHealPercent * 100).ToString("F0"),
                (Props.tendQuality * 100).ToString("F0"),
                (Props.restCostPercent * 100).ToString("F0"),
                (Props.foodCostPercent * 100).ToString("F0")
            );
        }


    }
}