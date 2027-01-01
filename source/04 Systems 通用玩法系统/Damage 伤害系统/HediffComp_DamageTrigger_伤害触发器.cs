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
            if (parent.TryGetComp<HediffComp_TraitSource>()?.HasActiveSource() == false) return;

            if (!ShouldTrigger(dinfo, totalDamageDealt))
            {
                return;
            }

            ApplyEffects(dinfo, totalDamageDealt);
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
        /// 同时注入攻击者上下文，使 rewards 中 target=Attacker/LastAttacker 可解析到本次伤害来源
        /// </summary>
        private void ApplyEffects(DamageInfo dinfo, float damageDealt)
        {
            Pawn pawn = base.Pawn;
            if (pawn == null) return;

            try
            {
                int currentTick = Find.TickManager.TicksGame;
                lastTriggerTick = currentTick;
                triggerCount++;

                // 提取攻击者（伤害来源），用于 Attacker/LastAttacker 目标解析
                Pawn attacker = dinfo.Instigator as Pawn;

                // ===== 统一入口：所有效果交给通用奖励执行器 =====
                // 把此次实际伤害传入供 Hediff 奖励的 hediffDurationPerDamage 与 hediffDurationBonusPerSeverity 使用
                // traitHolder = organizer = pawn（默认目标 Self/友军/敌人 从pawn展开搜索）
                QING_TraitRewardExecutor.ExecuteRewardListSimpleWithAttacker(Props.rewards, pawn, attacker, damageDealt);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"伤害触发器应用效果时出错: {ex}");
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

                // 阈值信息：仅当配置了阈值时才显示（未配置=受击即触发，无需展示阈值）
                if (Props.minDamageThreshold > 0 || Props.maxDamageThreshold > 0)
                {
                    sb.AppendLine("QING_DamageTrigger_Threshold".Translate(
                        Props.minDamageThreshold,
                        Props.maxDamageThreshold > 0 ? $" - {Props.maxDamageThreshold}" : "+"
                    ));
                }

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
                // 先收集实际可显示的标签，SoundPlay 等纯反馈型奖励不展示，Header 计数与实际行数保持一致
                if (Props.rewards != null && Props.rewards.Count > 0)
                {
                    List<string> displayLabels = new();
                    foreach (var reward in Props.rewards)
                    {
                        if (reward == null || !reward.IsValid) continue;
                        var label = GetRewardShortLabel(reward);
                        if (!label.NullOrEmpty())
                        {
                            displayLabels.Add(label);
                        }
                    }
                    if (displayLabels.Count > 0)
                    {
                        sb.AppendLine("QING_DamageTrigger_RewardsHeader".Translate(displayLabels.Count));
                        foreach (var label in displayLabels)
                        {
                            sb.AppendLine("QING_DamageTrigger_HediffItem".Translate(label));
                        }
                    }
                }

                return sb.ToString().TrimEndNewlines();
            }
        }

        /// <summary>
        /// 小工具：生成奖励紧凑状态标签（统一走通用奖励词条 QING_RewardLabels.xml）
        /// 逻辑已收敛至 QING_TraitRewardExecutor.GetRewardLabel，各组件无需各自维护 switch
        /// </summary>
        private static string GetRewardShortLabel(TraitRewardConfig reward)
        {
            return QING_TraitRewardExecutor.GetRewardLabel(reward);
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

            if (Props.minDamageThreshold > 0 || Props.maxDamageThreshold > 0)
            {
                if (Props.maxDamageThreshold > 0)
                    sb.AppendLine($"  伤害阈值: {Props.minDamageThreshold} - {Props.maxDamageThreshold}");
                else
                    sb.AppendLine($"  伤害阈值: {Props.minDamageThreshold}+");
            }
            else
            {
                sb.AppendLine("  伤害阈值: 无（受击即触发）");
            }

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

        // 只读面板接口，复用现有状态。
        internal int PanelRemaining => Props.maxTriggerCount > 0 ? Math.Max(0, Props.maxTriggerCount - triggerCount) : -1;
        internal int PanelCooldown => Props.cooldownTicks - (GenTicks.TicksGame - lastTriggerTick);
    }
}
