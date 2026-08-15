using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 伤害触发器组件（已统一至通用奖励系统）
    /// 监听角色受到的伤害，根据配置的条件触发通用奖励列表
    /// </summary>
    public class HediffComp_DamageTrigger : HediffComp
    {
        private HediffCompProperties_DamageTrigger Props => (HediffCompProperties_DamageTrigger)props;

        private int triggerCount = 0;
        private int lastTriggerTick = -999999;

        public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.Notify_PawnPostApplyDamage(dinfo, totalDamageDealt);

            if (!ShouldTrigger(dinfo, totalDamageDealt))
            {
                return;
            }

            ApplyEffects(totalDamageDealt);
        }

        private bool ShouldTrigger(DamageInfo dinfo, float damageDealt)
        {
            Pawn pawn = base.Pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead)
            {
                return false;
            }

            int currentTick = Find.TickManager.TicksGame;

            if (Props.cooldownTicks > 0 && currentTick - lastTriggerTick < Props.cooldownTicks)
            {
                return false;
            }

            if (Props.minDamageThreshold > 0 && damageDealt < Props.minDamageThreshold)
            {
                return false;
            }

            if (Props.maxDamageThreshold > 0 && damageDealt > Props.maxDamageThreshold)
            {
                return false;
            }

            if (Props.maxTriggerCount > 0 && triggerCount >= Props.maxTriggerCount)
            {
                return false;
            }

            if (Props.allowedDamageTypes != null && Props.allowedDamageTypes.Count > 0 && !Props.allowedDamageTypes.Contains(dinfo.Def))
            {
                return false;
            }

            if (Props.blockedDamageTypes != null && Props.blockedDamageTypes.Count > 0 && Props.blockedDamageTypes.Contains(dinfo.Def))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// 应用效果 - 直接调用通用奖励执行器，将 totalDamageDealt 传入供 hediffDurationPerDamage 计算
        /// </summary>
        private void ApplyEffects(float damageDealt)
        {
            Pawn pawn = base.Pawn;
            if (pawn == null) return;

            try
            {
                int currentTick = Find.TickManager.TicksGame;
                lastTriggerTick = currentTick;
                triggerCount++;

                // ===== 统一入口：所有效果交给通用奖励执行器 =====
                // 把此次实际伤害传入供 Hediff 奖励的 hediffDurationPerDamage 与 hediffDurationBonusPerSeverity 使用
                // traitHolder = organizer = pawn（默认目标 Self/友军/敌人 从pawn展开搜索）
                QING_TraitRewardExecutor.ExecuteRewardListSimple(Props.rewards, pawn, damageDealt);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 伤害触发器应用效果时出错: {ex}");
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref triggerCount, "QING_DamageTrigger_triggerCount", 0);
            Scribe_Values.Look(ref lastTriggerTick, "QING_DamageTrigger_lastTriggerTick", -999999);
        }

        public override string CompTipStringExtra
        {
            get
            {
                if (Props == null) return "";

                StringBuilder sb = new();

                sb.AppendLine("QING_DamageTrigger_Title".Translate());
                sb.AppendLine("QING_DamageTrigger_Threshold".Translate(
                    Props.minDamageThreshold,
                    Props.maxDamageThreshold > 0 ? $" - {Props.maxDamageThreshold}" : "+"
                ));

                // 冷却时间信息
                if (Props.cooldownTicks > 0)
                {
                    sb.AppendLine("QING_DamageTrigger_Cooldown".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(Props.cooldownTicks)));

                    int currentTick = Find.TickManager.TicksGame;
                    int ticksSinceLastTrigger = currentTick - lastTriggerTick;
                    int cooldownRemaining = Props.cooldownTicks - ticksSinceLastTrigger;
                    if (cooldownRemaining > 0)
                    {
                        sb.AppendLine("QING_DamageTrigger_CooldownStatus".Translate("QING_DamageTrigger_Remaining".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(cooldownRemaining))));
                    }
                    else
                    {
                        sb.AppendLine("QING_DamageTrigger_CooldownStatus".Translate("QING_DamageTrigger_Ready".Translate()));
                    }
                }

                // 触发次数信息
                if (Props.maxTriggerCount > 0)
                {
                    bool isExhausted = triggerCount >= Props.maxTriggerCount;
                    string status = isExhausted ? "QING_DamageTrigger_Exhausted".Translate() : "";
                    sb.AppendLine("QING_DamageTrigger_TriggerCount".Translate(triggerCount, Props.maxTriggerCount, status));
                }

                // 允许/禁止伤害类型
                if (Props.allowedDamageTypes != null && Props.allowedDamageTypes.Count > 0)
                {
                    sb.AppendLine("QING_DamageTrigger_AllowedDamageTypes".Translate());
                    foreach (var damageType in Props.allowedDamageTypes)
                    {
                        sb.AppendLine("QING_DamageTrigger_DamageTypeItem".Translate(damageType?.label ?? damageType?.defName ?? "QING_Unknown"));
                    }
                }
                if (Props.blockedDamageTypes != null && Props.blockedDamageTypes.Count > 0)
                {
                    sb.AppendLine("QING_DamageTrigger_BlockedDamageTypes".Translate());
                    foreach (var damageType in Props.blockedDamageTypes)
                    {
                        sb.AppendLine("QING_DamageTrigger_DamageTypeItem".Translate(damageType?.label ?? damageType?.defName ?? "QING_Unknown"));
                    }
                }

                // 奖励列表展示（复用死亡效果管理器的 Status Label 翻译，减少重复）
                if (Props.rewards != null && Props.rewards.Count > 0)
                {
                    sb.AppendLine("QING_DamageTrigger_RewardsHeader".Translate(Props.rewards.Count));
                    foreach (var reward in Props.rewards)
                    {
                        if (reward == null || !reward.IsValid) continue;
                        var label = GetRewardShortLabel(reward);
                        if (!label.NullOrEmpty())
                        {
                            sb.AppendLine("QING_DamageTrigger_HediffItem".Translate(label));
                        }
                    }
                }

                return sb.ToString().TrimEndNewlines();
            }
        }

        /// <summary>
        /// 小工具：根据奖励类型生成紧凑状态标签
        /// 逻辑与死亡效果管理器的 GetRewardLabel 保持一致，以复用翻译
        /// </summary>
        private static string GetRewardShortLabel(TraitRewardConfig reward)
        {
            switch (reward.rewardType)
            {
                case TraitRewardType.Explosion:
                    return "QING_DeathEffect_Explosion_Label".Translate(
                        reward.explosionRadius.ToString("F1"),
                        reward.explosionDamage.ToString());

                case TraitRewardType.HediffInRadius:
                    return "QING_DeathEffect_Status_Label".Translate(
                        reward.hediffDef?.label ?? "Unknown",
                        reward.targetRadius.ToString("F1"));

                case TraitRewardType.MoodInRadius:
                    return "QING_DeathEffect_Mood_Label".Translate(
                        DefDatabase<ThoughtDef>.GetNamedSilentFail(reward.thoughtDef)?.label ?? "Unknown",
                        reward.moodMultiplier);

                case TraitRewardType.VisualEffect:
                    return "QING_DeathEffect_Visual_Label".Translate(
                        reward.visualEffectType ?? "Gas",
                        reward.visualEffectRadius.ToString("F1"));

                case TraitRewardType.Hediff:
                    string hediffName = reward.hediffDef?.label ?? reward.hediffDef?.defName ?? "Unknown";
                    string dur = reward.hediffDuration > 0
                        ? $" ({reward.hediffDuration / 60f:F1}s)"
                        : "";
                    string mode = reward.hediffStackMode != HediffStackMode.Refresh
                        ? $" [{reward.hediffStackMode}]"
                        : "";
                    return hediffName + dur + mode;

                case TraitRewardType.HediffRemove:
                    return "-" + (reward.hediffDefToRemove?.label ?? reward.hediffDefToRemove?.defName ?? "Unknown");

                case TraitRewardType.AbilityGive:
                    int abilityCount = reward.abilitiesToGive?.Count ?? 0;
                    return abilityCount > 0
                        ? $"Ability+ ×{abilityCount}"
                        : "Ability+";

                case TraitRewardType.SoundPlay:
                    return "\u266A " + (reward.soundDef?.label ?? "Sound");

                case TraitRewardType.SpawnItem:
                    return reward.thingDef != null
                        ? $"Drop:{reward.thingDef.label}×{reward.stackCount}"
                        : "DropItem";

                case TraitRewardType.Heal:
                    return "Heal";

                case TraitRewardType.HemogenGain:
                    return "Hemogen";

                default:
                    return null;
            }
        }

        public override string CompDebugString()
        {
            StringBuilder sb = new();

            sb.AppendLine("QING_DamageTrigger:");
            sb.AppendLine($"  触发次数: {triggerCount}{(Props.maxTriggerCount > 0 ? $" / {Props.maxTriggerCount}" : "")}");

            if (Props.cooldownTicks > 0)
            {
                int currentTick = Find.TickManager.TicksGame;
                int ticksSinceLastTrigger = currentTick - lastTriggerTick;
                int cooldownRemaining = Props.cooldownTicks - ticksSinceLastTrigger;
                if (cooldownRemaining > 0)
                {
                    sb.AppendLine($"  冷却剩余: {cooldownRemaining} ticks ({cooldownRemaining / 60f:F1}秒)");
                }
                else
                {
                    sb.AppendLine("  冷却: 就绪");
                }
            }

            if (Props.maxDamageThreshold > 0)
                sb.AppendLine($"  伤害阈值: {Props.minDamageThreshold} - {Props.maxDamageThreshold}");
            else
                sb.AppendLine($"  伤害阈值: {Props.minDamageThreshold}+");

            if (Props.allowedDamageTypes != null && Props.allowedDamageTypes.Count > 0)
                sb.AppendLine($"  允许伤害类型: {string.Join(", ", Props.allowedDamageTypes.Select(d => d.label))}");

            if (Props.blockedDamageTypes != null && Props.blockedDamageTypes.Count > 0)
                sb.AppendLine($"  禁止伤害类型: {string.Join(", ", Props.blockedDamageTypes.Select(d => d.label))}");

            // 奖励调试明细
            if (Props.rewards != null && Props.rewards.Count > 0)
            {
                sb.AppendLine($"  奖励列表 ({Props.rewards.Count}):");
                int idx = 0;
                foreach (var r in Props.rewards)
                {
                    idx++;
                    if (r == null) { sb.AppendLine($"    [{idx}] (null)"); continue; }
                    var shortLabel = GetRewardShortLabel(r);
                    string extras = "";
                    if (r.rewardType == TraitRewardType.Hediff)
                    {
                        if (r.hediffDurationPerDamage > 0f) extras += $", durationPerDamage={r.hediffDurationPerDamage}";
                        if (r.hediffDurationBonusHediff != null) extras += $", bonusHediff={r.hediffDurationBonusHediff.defName}×{r.hediffDurationBonusPerSeverity}";
                    }
                    sb.AppendLine($"    [{idx}] {r.rewardType}: {shortLabel ?? "(invalid)"}{extras}");
                }
            }

            return sb.ToString().TrimEnd();
        }
    }
}
