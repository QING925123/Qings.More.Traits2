using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// QING_ 技能状态效果扩展：给目标/自身/范围内施加或移除 Hediff
    /// 
    /// 定位：替代并超越原版 CompProperties_AbilityGiveHediff。
    /// 原版只支持"贴一个 Hediff + 简单目标开关"；本扩展支持：
    /// - 目标选择：施加对象可配置为施法者自身（applyToCaster）、圈选目标、或 AoE 范围内所有 Pawn
    /// - 完整状态控制：severity、指定身体部位、持续时间（含按属性倍率缩放）、堆叠模式（刷新/累加/重置）、移除模式
    /// - 目标筛选：范围内可只影响友军/敌人/有机体
    /// - 来源标记：通过 QING 通用来源组件记录施加者（供后续条件检测/状态机使用）
    /// 
    /// 用法：挂在 &lt;QING_Traits.QING_AbilityDef&gt; 的 modExtensions 中，可与其他扩展堆叠。
    /// </summary>
    public class QING_AbilityExtension_Hediff : QING_AbilityExtension
    {
        /// <summary>要施加/移除的 Hediff 定义（必填）</summary>
        public HediffDef hediff;

        /// <summary>施加到指定身体部位（null=全身，按 HediffDef 默认）</summary>
        public BodyPartDef bodyPartToApply;

        /// <summary>初始严重度（-1=使用 HediffDef 默认严重度）</summary>
        public float severity = -1f;

        /// <summary>是否将状态施加到施法者自身（false=施加到圈选目标/AoE 目标）</summary>
        public bool applyToCaster = false;

        /// <summary>是否强制只影响施法者自身（true 时忽略圈选目标，常用于"对自身释放"）</summary>
        public bool applyToSelfOnly = false;

        /// <summary>覆盖 AoE 半径（格）。0=使用 QING_AbilityDef.radius；此字段用于扩展级单独指定范围</summary>
        public float radiusOverride = 0f;

        /// <summary>堆叠模式：Refresh 刷新 / Accumulate 累加严重度 / Reset 只重置剩余时间（默认 Refresh）</summary>
        public HediffStackMode stackMode = HediffStackMode.Refresh;

        /// <summary>true=执行"移除该 Hediff"而非施加（配合 hediff 字段）</summary>
        public bool removeOnApply = false;

        /// <summary>按目标角色的该属性值缩放持续时间（如 PsychicSensitivity），null=不缩放</summary>
        public StatDef durationMultiplier;

        /// <summary>true=按施法者的属性值缩放（durationMultiplier 生效时），false=按目标属性</summary>
        public bool durationMultiplierFromCaster = false;

        /// <summary>AoE 范围内仅影响友军（与施法者同派系），false=影响范围内全部 Pawn</summary>
        public bool targetFriendlyOnly = false;

        /// <summary>AoE 范围内仅影响敌人，false=不限制</summary>
        public bool targetEnemiesOnly = false;

        /// <summary>仅影响有机生物（排除机械族），false=不限</summary>
        public bool targetOrganicOnly = false;

        /// <summary>是否记录来源标记（HediffComp_TraitSource），默认 true。供后续条件检测识别"谁施加的"</summary>
        public bool recordSource = true;

        /// <summary>施法成功后是否弹出消息提示，默认 false（静默施加，需要提示时可配合 Message 扩展或开启本项）</summary>
        public bool showMessage = false;

        /// <summary>消息翻译 key（可选）。留空时使用通用 key：施加 QING_AbilityHediff_Applied / 移除 QING_AbilityHediff_Removed</summary>
        public string messageKey = "";

        /// <summary>是否仅向玩家阵营角色显示消息，默认 true</summary>
        public bool showMessageToPlayerOnly = true;

        /// <summary>
        /// 施法执行：按目标配置施加/移除状态。
        /// </summary>
        public override void Apply(QING_Ability ability, LocalTargetInfo target, LocalTargetInfo dest)
        {
            if (ability == null || ability.pawn == null)
            {
                return;
            }

            // 防御性检查：Hediff 定义必须有效
            if (hediff == null)
            {
                LogUtil.Warning("[QING_AbilityExtension_Hediff] hediff 为 null，请检查 XML 配置");
                return;
            }

            // 1. 决定"实际要生效的目标 Pawn 列表"
            List<Pawn> targets = ResolveApplyTargets(ability, target);

            // 2. 决定持续时间（tick）
            int durationTicks = ResolveDurationTicks(ability, targets);

            // 3. 逐个目标施加/移除
            for (int i = 0; i < targets.Count; i++)
            {
                Pawn p = targets[i];
                if (p == null || p.Dead)
                {
                    continue;
                }
                if (removeOnApply)
                {
                    RemoveHediff(p);
                }
                else
                {
                    ApplyHediff(ability, p, durationTicks);
                }
            }

            // 4. 施加/移除成功后的消息反馈（可选）
            if (showMessage && targets.Count > 0)
            {
                ShowResultMessage(ability);
            }
        }

        /// <summary>
        /// 显示施加/移除成功消息。
        /// 使用自定义 messageKey（若配置）或通用翻译 key，支持 {0}=施法者 {1}=技能名 {2}=状态名。
        /// </summary>
        private void ShowResultMessage(QING_Ability ability)
        {
            Pawn caster = ability.pawn;
            if (showMessageToPlayerOnly && !caster.IsColonistPlayerControlled)
            {
                return;
            }

            // 优先使用自定义 key，否则用通用 key
            string key = !messageKey.NullOrEmpty() ? messageKey
                : (removeOnApply ? "QING_AbilityHediff_Removed" : "QING_AbilityHediff_Applied");

            string text;
            try
            {
                // 通用 key 需要 {0}/{1}/{2} 三个参数
                text = key.Translate(caster.LabelShort, ability.def.label, hediff.LabelCap);
            }
            catch (System.Exception ex)
            {
                // 自定义 key 参数数量不符时回退为无参数翻译，避免红字
                LogUtil.Warning($"[QING_AbilityExtension_Hediff] 消息翻译异常({key})，已回退: {ex.Message}");
                text = key.Translate();
            }

            if (caster.Spawned)
            {
                Messages.Message(text, caster, MessageTypeDefOf.NeutralEvent);
            }
            else
            {
                Messages.Message(text, MessageTypeDefOf.NeutralEvent);
            }
        }

        /// <summary>
        /// 解析本次实际生效的目标 Pawn 列表。
        /// 优先级：applyToSelfOnly &gt; applyToCaster &gt; 范围/目标模式。
        /// </summary>
        private List<Pawn> ResolveApplyTargets(QING_Ability ability, LocalTargetInfo target)
        {
            List<Pawn> result = [];

            Pawn caster = ability.pawn;

            // 仅自身
            if (applyToSelfOnly)
            {
                if (caster.Spawned)
                {
                    result.Add(caster);
                }
                return result;
            }

            // 施加到施法者自身
            if (applyToCaster)
            {
                if (caster.Spawned)
                {
                    result.Add(caster);
                }
                return result;
            }

            // 使用扩展级半径覆盖（>0 时按 AoE 处理）
            QING_AbilityDef qDef = ability.QDef;
            float effectiveRadius = radiusOverride > 0f ? radiusOverride : (qDef != null ? qDef.radius : 0f);

            if (effectiveRadius > 0f)
            {
                // 范围影响：收集目标格周围符合筛选条件的 Pawn
                Map map = caster.Map;
                if (map == null || !target.IsValid)
                {
                    return result;
                }
                IntVec3 center = target.Cell;
                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p == null || p.Dead || !p.Spawned)
                    {
                        continue;
                    }
                    if (p.Position.DistanceTo(center) > effectiveRadius)
                    {
                        continue;
                    }
                    if (!PassTargetFilter(caster, p))
                    {
                        continue;
                    }
                    result.Add(p);
                }
                return result;
            }

            // 单体目标：优先取圈选目标；若目标为空（Self 场景），回退到施法者
            Pawn targetPawn = target.Pawn;
            if (targetPawn != null && !targetPawn.Dead)
            {
                result.Add(targetPawn);
            }
            else if (caster.Spawned)
            {
                result.Add(caster);
            }
            return result;
        }

        /// <summary>
        /// 目标筛选：是否允许该目标被影响（友军/敌人/有机体过滤）。
        /// </summary>
        private bool PassTargetFilter(Pawn caster, Pawn p)
        {
            // 友军限制
            if (targetFriendlyOnly && p.Faction != caster.Faction)
            {
                return false;
            }
            // 敌人限制
            if (targetEnemiesOnly && !p.HostileTo(caster))
            {
                return false;
            }
            // 有机体限制（排除机械族）
            if (targetOrganicOnly && p.RaceProps.IsMechanoid)
            {
                return false;
            }
            return true;
        }

        /// <summary>
        /// 计算持续时间（tick）。
        /// 规则：优先取 QING_AbilityDef.durationTimeTicks；若为 0 则用原版 Ability_Duration（秒→tick）；
        /// 再叠加 durationMultiplier 属性倍率（按目标或施法者）。
        /// </summary>
        private int ResolveDurationTicks(QING_Ability ability, List<Pawn> targets)
        {
            QING_AbilityDef qDef = ability.QDef;
            int durationTicks;
            if (qDef != null && qDef.durationTimeTicks > 0)
            {
                durationTicks = qDef.durationTimeTicks;
            }
            else
            {
                // 回退到原版 statBases Ability_Duration（单位秒）
                float seconds = ability.def.GetStatValueAbstract(StatDefOf.Ability_Duration, ability.pawn);
                durationTicks = seconds.SecondsToTicks();
            }

            // 属性倍率缩放
            if (durationMultiplier != null)
            {
                // 取目标属性（默认）或施法者属性
                Pawn statPawn = durationMultiplierFromCaster ? ability.pawn
                    : (targets != null && targets.Count > 0 ? targets[0] : ability.pawn);
                if (statPawn != null)
                {
                    durationTicks = (int)(durationTicks * statPawn.GetStatValue(durationMultiplier));
                }
            }

            return durationTicks > 0 ? durationTicks : 0;
        }

        /// <summary>
        /// 向目标施加 Hediff，并应用严重度、持续时间、身体部位、堆叠模式与来源标记。
        /// </summary>
        private void ApplyHediff(QING_Ability ability, Pawn pawn, int durationTicks)
        {
            if (pawn.health == null || pawn.health.hediffSet == null)
            {
                return;
            }

            // 解析身体部位（bodyPartToApply 为空则用 null=全身，由 HediffDef 决定）
            BodyPartRecord part = null;
            if (bodyPartToApply != null)
            {
                foreach (BodyPartRecord bp in pawn.health.hediffSet.GetNotMissingParts())
                {
                    if (bp.def == bodyPartToApply)
                    {
                        part = bp;
                        break;
                    }
                }
            }

            // 堆叠模式处理
            Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(hediff);
            if (existing != null)
            {
                switch (stackMode)
                {
                    case HediffStackMode.Accumulate:
                        // 累加：在已有严重度基础上叠加
                        float add = severity >= 0f ? severity : existing.Severity;
                        // 防御：限制到 HediffDef.maxSeverity，避免 severity 无限膨胀导致数值/性能异常
                        float newSeverity = existing.Severity + add;
                        if (hediff.maxSeverity > 0f)
                        {
                            newSeverity = Mathf.Min(newSeverity, hediff.maxSeverity);
                        }
                        existing.Severity = newSeverity;
                        return;
                    case HediffStackMode.Reset:
                        // 重置：只刷新剩余时间，不碰严重度
                        ResetTicksToDisappear(existing, durationTicks);
                        return;
                    case HediffStackMode.Refresh:
                    default:
                        // 刷新：移除旧实例，重建（保证严重度/部位设置生效）
                        pawn.health.RemoveHediff(existing);
                        break;
                }
            }

            // 创建并施加新 Hediff
            Hediff hediffInstance = HediffMaker.MakeHediff(hediff, pawn, part);
            if (hediffInstance == null)
            {
                LogUtil.Warning($"[QING_AbilityExtension_Hediff] MakeHediff 失败: {hediff.defName}");
                return;
            }

            // 严重度覆盖
            if (severity >= 0f)
            {
                hediffInstance.Severity = severity;
            }

            // 持续时间：写入 HediffComp_Disappears
            if (durationTicks > 0)
            {
                HediffComp_Disappears disappears = hediffInstance.TryGetComp<HediffComp_Disappears>();
                if (disappears != null)
                {
                    disappears.ticksToDisappear = durationTicks;
                }
            }

            // 来源标记（记录施法者，供条件检测识别）
            if (recordSource)
            {
                HediffComp_TraitSource source = hediffInstance.TryGetComp<HediffComp_TraitSource>();
                if (source != null)
                {
                    source.sourcePawn = ability.pawn;
                }
            }

            pawn.health.AddHediff(hediffInstance);
        }

        /// <summary>
        /// 刷新 Hediff 的剩余消失时间（Reset 堆叠模式用）。
        /// </summary>
        private static void ResetTicksToDisappear(Hediff hediffInstance, int durationTicks)
        {
            if (durationTicks <= 0)
            {
                return;
            }
            HediffComp_Disappears disappears = hediffInstance.TryGetComp<HediffComp_Disappears>();
            if (disappears != null)
            {
                disappears.ticksToDisappear = durationTicks;
            }
        }

        /// <summary>
        /// 从目标身上移除指定的 Hediff（removeOnApply=true 时调用）。
        /// </summary>
        private void RemoveHediff(Pawn pawn)
        {
            if (pawn.health == null || pawn.health.hediffSet == null)
            {
                return;
            }
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                if (hediffs[i].def == hediff)
                {
                    pawn.health.RemoveHediff(hediffs[i]);
                }
            }
        }
    }
}
