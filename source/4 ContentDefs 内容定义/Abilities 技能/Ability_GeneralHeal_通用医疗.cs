using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用范围治疗技能组件属性 - 可复用的医疗效果配置
    /// 专注于纯治疗功能，不包含资源消耗（资源消耗由 CompAbilityEffect_ResourceCost 独立处理）
    /// 
    /// 设计理念：
    /// - 单一职责原则：仅负责治疗逻辑，资源消耗交给专用组件
    /// - 高度可配置：支持自定义半径、质量、目标过滤等参数
    /// - 广泛复用性：任何需要范围治疗的技能都可以使用此组件
    /// 
    /// 使用场景：
    /// 1. 舍己救人：低质量大范围紧急治疗
    /// 2. 神圣治愈：高质量小范围精确治疗
    /// 3. 群体恢复：中等质量中范围团队治疗
    /// </summary>
    public class CompProperties_AbilityGeneralHeal : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 治疗半径（格）- 技能影响范围
        /// </summary>
        public float healRadius = 3f;

        /// <summary>
        /// 伤口包扎百分比（0-1）- 对每个伤口的包扎比例
        /// 1.0 = 包扎100%的可治疗伤口
        /// 0.5 = 仅包扎50%的伤口（随机选择）
        /// </summary>
        public float woundHealPercent = 1.0f;

        /// <summary>
        /// 治疗质量（0-1）- 影响伤口愈合速度和感染风险
        /// 0.3 = 低质量（30%）- 紧急包扎水平
        /// 0.8 = 高质量（80%）- 专业医疗水平
        /// 1.0 = 完美质量（100%）- 专家级治疗
        /// </summary>
        public float tendQuality = 0.3f;

        /// <summary>
        /// 是否仅治疗友方单位（同一派系）
        /// true = 只治疗友方（推荐用于治疗技能）
        /// false = 治疗范围内所有单位（包括敌人）
        /// </summary>
        public bool targetFriendlyOnly = true;

        /// <summary>
        /// 是否显示治疗消息
        /// </summary>
        public bool showMessages = true;

        /// <summary>
        /// 是否绘制范围指示器（施法预览时显示）
        /// </summary>
        public bool showRadius = true;

        /// <summary>
        /// 最大治疗单位数量限制（0表示无限制）
        /// 用于平衡强力技能，避免一次治疗过多单位
        /// </summary>
        public int maxTargets = 0;

        public CompProperties_AbilityGeneralHeal()
        {
            this.compClass = typeof(CompAbilityEffect_GeneralHeal);
        }
    }

    /// <summary>
    /// 通用范围治疗技能效果实现 - 可复用的医疗逻辑组件
    /// 
    /// 核心功能：
    /// - 范围内友方单位的伤口检测和包扎
    /// - 可配置的治疗质量和范围
    /// - 视觉特效系统（治疗十字、光线等）
    /// - 详细的消息反馈系统
    /// 
    /// 组件化设计：
    /// - 此组件仅处理治疗逻辑
    /// - 资源消耗验证/扣除由 CompAbilityEffect_ResourceCost 处理
    /// - 目标选择由 Verb_CastAbility 的 targetParams 控制
    /// 
    /// XML配置示例：
    /// <li Class="QING_Traits.CompProperties_AbilityGeneralHeal">
    ///   <healRadius>5</healRadius>
    ///   <tendQuality>0.8</tendQuality>
    ///   <targetFriendlyOnly>true</targetFriendlyOnly>
    ///   <maxTargets>10</maxTargets>
    /// </li>
    /// </summary>
    public class CompAbilityEffect_GeneralHeal : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilityGeneralHeal Props => (CompProperties_AbilityGeneralHeal)this.props;

        /// <summary>
        /// 绘制范围指示器 - 在施法预览时显示治疗范围
        /// 帮助玩家直观了解技能影响区域
        /// </summary>
        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            base.DrawEffectPreview(target);

            if (Props.showRadius && this.parent.pawn != null && this.parent.pawn.Spawned)
            {
                // 绘制指定半径的圆形范围指示器
                GenDraw.DrawRadiusRing(target.Cell, Props.healRadius);
            }
        }

        /// <summary>
        /// 验证目标是否有效 - 检查治疗条件是否满足
        /// 验证内容：
        /// 1. 施法者存活状态
        /// 2. 范围内是否存在可治疗的目标
        /// 注意：资源验证由 ResourceCost 组件独立处理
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
                    Messages.Message("QING_GeneralHeal_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 检查目标位置是否有可治疗的单位
            if (!TargetHasTreatablePawns(target))
            {
                if (throwMessages)
                    Messages.Message("QING_GeneralHeal_NoTargets".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 检查目标位置范围内是否有可治疗的单位
        /// 根据配置决定是否仅检查友方单位
        /// </summary>
        private bool TargetHasTreatablePawns(LocalTargetInfo target)
        {
            if (this.parent.pawn == null || this.parent.pawn.Map == null)
                return false;

            // 获取范围内的可治疗单位
            var treatablePawns = GetTreatablePawnsInRadius(target);

            return treatablePawns.Count > 0;
        }

        /// <summary>
        /// 获取指定位置范围内所有可治疗的单位
        /// 应用目标过滤规则（友方/全部）和最大数量限制
        /// </summary>
        private List<Pawn> GetTreatablePawnsInRadius(LocalTargetInfo target)
        {
            if (this.parent.pawn == null || this.parent.pawn.Map == null)
                return [];

            // 基础查询：获取范围内的所有存活单位
            var pawnsInRadius = this.parent.pawn.Map.mapPawns.AllPawnsSpawned
                .Where(p => p != this.parent.pawn && // 排除施法者自身
                       p.Position.DistanceTo(target.Cell) <= Props.healRadius &&
                       !p.Dead && // 排除死亡单位
                       HasTreatableInjuries(p)) // 仅包含有可治疗伤口的单位
                .ToList();

            // 应用友方过滤
            if (Props.targetFriendlyOnly)
            {
                pawnsInRadius = pawnsInRadius
                    .Where(p => p.Faction == this.parent.pawn.Faction)
                    .ToList();
            }

            // 应用最大数量限制
            if (Props.maxTargets > 0 && pawnsInRadius.Count > Props.maxTargets)
            {
                // 随机选择指定数量的目标（优先治疗重伤员可通过排序优化）
                pawnsInRadius = pawnsInRadius
                    .OrderBy(p => Guid.NewGuid()) // 随机排序
                    .Take(Props.maxTargets)
                    .ToList();
            }

            return pawnsInRadius;
        }

        /// <summary>
        /// 检查单位是否有可治疗的伤口
        /// 判断标准：存在未完全愈合且可以包扎的 Hediff_Injury
        /// </summary>
        private bool HasTreatableInjuries(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null)
                return false;

            return pawn.health.hediffSet.hediffs
                .Any(h => h is Hediff_Injury injury && injury.TendableNow());
        }

        /// <summary>
        /// 应用治疗效果 - 执行范围治疗的核心逻辑
        /// 执行流程：
        /// 1. 获取范围内的可治疗单位列表
        /// 2. 对每个单位执行伤口包扎
        /// 3. 显示治疗消息和视觉特效
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            if (caster == null || caster.Dead)
                return;

            // 1. 获取并治疗目标范围内的受伤角色
            List<Pawn> treatedPawns = TreatWoundsInRadius(caster, target);

            // 2. 显示总体效果消息
            if (Props.showMessages && caster.IsColonistPlayerControlled && treatedPawns.Count > 0)
            {
                Messages.Message(
                    "QING_GeneralHeal_Applied".Translate(caster.LabelShort, treatedPawns.Count),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            // 3. 添加视觉特效（在目标位置）
            if (caster.Spawned && target.Cell.IsValid)
            {
                SpawnVisualEffects(caster, target);
            }
        }

        /// <summary>
        /// 治疗半径内的所有可治疗单位
        /// 返回成功治疗的单位列表（用于统计和消息显示）
        /// </summary>
        private List<Pawn> TreatWoundsInRadius(Pawn caster, LocalTargetInfo target)
        {
            if (caster.Map == null || !target.Cell.IsValid)
                return [];

            // 获取范围内的可治疗单位
            List<Pawn> targetsToTreat = GetTreatablePawnsInRadius(target);
            List<Pawn> successfullyTreated = [];

            int totalWoundsTended = 0;

            foreach (Pawn targetPawn in targetsToTreat)
            {
                int woundsTended = TendPawnWounds(targetPawn);

                if (woundsTended > 0)
                {
                    successfullyTreated.Add(targetPawn);
                    totalWoundsTended += woundsTended;

                    // 显示单个单位的治疗消息
                    if (Props.showMessages && targetPawn.IsColonistPlayerControlled)
                    {
                        Messages.Message(
                            "QING_GeneralHeal_PawnTended".Translate(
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

            // 显示治疗总结消息
            if (Props.showMessages && successfullyTreated.Count > 0 && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_GeneralHeal_Summary".Translate(
                        caster.LabelShort,
                        successfullyTreated.Count,
                        totalWoundsTended
                    ),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            return successfullyTreated;
        }

        /// <summary>
        /// 包扎单个角色的所有可治疗伤口
        /// 使用环世界原生的伤口包扎系统（Hediff_Injury.Tended方法）
        /// 支持部分包扎（通过woundHealPercent控制）
        /// </summary>
        /// <param name="pawn">要治疗的角色</param>
        /// <returns>实际包扎的伤口数量</returns>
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

            // 应用部分包扎逻辑（如果配置了非100%包扎率）
            List<Hediff_Injury> woundsToTend = wounds;

            if (Props.woundHealPercent < 1.0f)
            {
                // 随机选择部分伤口进行包扎
                int tendCount = Mathf.Max(1, Mathf.FloorToInt(wounds.Count * Props.woundHealPercent));
                woundsToTend = wounds
                    .OrderBy(x => Guid.NewGuid()) // 随机打乱顺序
                    .Take(tendCount)
                    .ToList();
            }

            // 执行包扎操作
            foreach (Hediff_Injury injury in woundsToTend)
            {
                // 使用环世界原生的Tended方法进行包扎
                // 参数说明：
                // - 第一个参数：基础治疗质量（限制为配置值）
                // - 第二个参数：最大允许治疗质量（同上，确保不超过配置）
                // - 第三个参数：治疗者等级（1表示基础水平）
                injury.Tended(Props.tendQuality, Props.tendQuality, 1);
                tendedCount++;

                // 添加伤口愈合视觉效果（微小火花）
                if (pawn.Spawned)
                {
                    FleckMaker.ThrowMicroSparks(pawn.DrawPos + new Vector3(0, 0, 0.2f), pawn.Map);
                }
            }

            // 如果成功包扎了伤口，尝试降低感染风险
            if (tendedCount > 0 && pawn.health != null)
            {
                // 基于治疗质量少量降低伤口感染严重程度
                float infectionReduction = Mathf.Min(5f * Props.tendQuality, pawn.health.summaryHealth.SummaryHealthPercent * 0.1f);

                if (infectionReduction > 0.01f)
                {
                    HealthUtility.AdjustSeverity(pawn, HediffDefOf.WoundInfection, -infectionReduction * 0.1f);
                }
            }

            return tendedCount;
        }

        /// <summary>
        /// 生成视觉特效 - 在目标位置显示治疗相关的粒子效果
        /// 特效层次：
        /// 1. 中心标记：治疗十字图标
        /// 2. 范围光效：随机分布的光芒粒子
        /// 3. 连线效果：施法者到目标的能量连线
        /// </summary>
        private void SpawnVisualEffects(Pawn caster, LocalTargetInfo target)
        {
            Map map = caster.Map;

            // 1. 在目标中心显示治疗十字图标
            FleckMaker.ThrowMetaIcon(target.Cell, map, FleckDefOf.HealingCross);

            // 2. 范围内的散射光芒效果（模拟治疗能量扩散）
            for (int i = 0; i < 8; i++)
            {
                Vector3 randomPos = target.Cell.ToVector3Shifted() + new Vector3(
                    Rand.Range(-Props.healRadius, Props.healRadius),
                    0,
                    Rand.Range(-Props.healRadius, Props.healRadius)
                );
                FleckMaker.ThrowLightningGlow(randomPos, map, 1.5f);
            }

            // 3. 施法者到目标的能量连线（如果目标和施法者不在同一位置）
            if (caster.Position != target.Cell)
            {
                // 施法者位置的光芒
                FleckMaker.ThrowLightningGlow(caster.DrawPos, map, 1.2f);

                // 连线路径上的节点光芒
                for (int i = 0; i < 3; i++)
                {
                    Vector3 pos = Vector3.Lerp(
                        caster.DrawPos,
                        target.Cell.ToVector3Shifted(),
                        (i + 1) * 0.25f
                    );
                    FleckMaker.ThrowLightningGlow(pos, map, 1.0f);
                }
            }
        }

        /// <summary>
        /// 获取鼠标悬停时显示的治疗信息tooltip
        /// 展示治疗范围、质量和包扎率等关键参数
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_GeneralHeal_Tooltip".Translate(
                Props.healRadius.ToString("F0"),
                (Props.woundHealPercent * 100).ToString("F0"),
                (Props.tendQuality * 100).ToString("F0"),
                Props.targetFriendlyOnly ? "QING_GeneralHeal_FriendlyOnly".Translate() : "QING_GeneralHeal_AllTargets".Translate()
            );
        }
    }
}
