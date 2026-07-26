using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 伤害触发器组件：监听角色受到的伤害，根据条件触发各种效果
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

        private void ApplyEffects(float damageDealt)
        {
            Pawn pawn = base.Pawn;
            if (pawn == null)
            {
                return;
            }

            try
            {
                int currentTick = Find.TickManager.TicksGame;
                lastTriggerTick = currentTick;
                triggerCount++;

                int bonusDurationTicks = CalculateBonusDuration(pawn);

                if (Props.hediffsToAdd != null && Props.hediffsToAdd.Count > 0)
                {
                    foreach (var hediffToAdd in Props.hediffsToAdd)
                    {
                        AddHediff(pawn, hediffToAdd, damageDealt, bonusDurationTicks);
                    }
                }

                if (Props.hediffsToRemove != null && Props.hediffsToRemove.Count > 0)
                {
                    foreach (HediffDef hediffDef in Props.hediffsToRemove)
                    {
                        RemoveHediff(pawn, hediffDef);
                    }
                }

                if (Props.abilitiesToGive != null && Props.abilitiesToGive.Count > 0)
                {
                    GiveAbilities(pawn);
                }

                Props.soundOnTrigger?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map, false));
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 伤害触发器应用效果时出错: {ex}");
            }
        }

        private int CalculateBonusDuration(Pawn pawn)
        {
            if (Props.durationBonusHediff == null)
            {
                return 0;
            }

            Hediff bonusHediff = pawn.health.hediffSet.GetFirstHediffOfDef(Props.durationBonusHediff);
            if (bonusHediff != null && Props.durationBonusPerSeverity > 0)
            {
                return Mathf.RoundToInt(bonusHediff.Severity * Props.durationBonusPerSeverity);
            }

            return 0;
        }

        private void AddHediff(Pawn pawn, HediffToAddConfig config, float damageDealt, int bonusDurationTicks)
        {
            if (config.hediffDef == null)
            {
                return;
            }

            Hediff existingHediff = pawn.health.hediffSet.GetFirstHediffOfDef(config.hediffDef);

            int durationTicks = config.durationTicks;
            if (config.durationPerDamage > 0)
            {
                durationTicks += Mathf.RoundToInt(damageDealt * config.durationPerDamage);
            }
            durationTicks += bonusDurationTicks;

            if (existingHediff != null)
            {
                switch (config.stackMode)
                {
                    case StackMode.Refresh:
                        if (existingHediff is HediffWithComps hediffWithComps)
                        {
                            var disappearsComp = hediffWithComps.TryGetComp<HediffComp_Disappears>();
                            if (disappearsComp != null)
                            {
                                disappearsComp.ticksToDisappear = durationTicks;
                            }
                        }
                        break;

                    case StackMode.Accumulate:
                        existingHediff.Severity += config.severityToAdd;
                        break;

                    case StackMode.Reset:
                        existingHediff.Severity = config.severityToAdd;
                        break;
                }
            }
            else
            {
                Hediff newHediff = HediffMaker.MakeHediff(config.hediffDef, pawn);
                newHediff.Severity = config.severityToAdd;

                if (durationTicks > 0 && newHediff is HediffWithComps newHediffWithComps)
                {
                    var disappearsComp = newHediffWithComps.TryGetComp<HediffComp_Disappears>();
                    if (disappearsComp != null)
                    {
                        disappearsComp.ticksToDisappear = durationTicks;
                    }
                }

                pawn.health.AddHediff(newHediff);
            }
        }

        private void RemoveHediff(Pawn pawn, HediffDef hediffDef)
        {
            if (hediffDef == null)
            {
                return;
            }

            Hediff hediffToRemove = pawn.health.hediffSet.GetFirstHediffOfDef(hediffDef);
            if (hediffToRemove != null)
            {
                pawn.health.RemoveHediff(hediffToRemove);
            }
        }

        private void GiveAbilities(Pawn pawn)
        {
            if (pawn.abilities == null)
            {
                return;
            }

            foreach (AbilityDef abilityDef in Props.abilitiesToGive)
            {
                if (abilityDef != null && !pawn.abilities.abilities.Any(a => a.def == abilityDef))
                {
                    pawn.abilities.GainAbility(abilityDef);
                }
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
                if (Props == null)
                    return "";

                StringBuilder sb = new();
                
                sb.AppendLine("QING_DamageTrigger_Title".Translate());
                sb.AppendLine("QING_DamageTrigger_Threshold".Translate(
                    Props.minDamageThreshold,
                    Props.maxDamageThreshold > 0 ? $" - {Props.maxDamageThreshold}" : "+"
                ));
                
                // 冷却时间信息
                if (Props.cooldownTicks > 0)
                {
                    float cooldownSeconds = Props.cooldownTicks / 60f;
                    sb.AppendLine("QING_DamageTrigger_Cooldown".Translate(cooldownSeconds.ToString("F1")));
                    
                    // 计算剩余冷却时间
                    int currentTick = Find.TickManager.TicksGame;
                    int ticksSinceLastTrigger = currentTick - lastTriggerTick;
                    int cooldownRemaining = Props.cooldownTicks - ticksSinceLastTrigger;
                    if (cooldownRemaining > 0)
                    {
                        float remainingSeconds = cooldownRemaining / 60f;
                        sb.AppendLine("QING_DamageTrigger_CooldownStatus".Translate("QING_DamageTrigger_Remaining".Translate(remainingSeconds.ToString("F1"))));
                    }
                    else
                    {
                        sb.AppendLine("QING_DamageTrigger_CooldownStatus".Translate("QING_DamageTrigger_Ready".Translate()));
                    }
                }
                
                // 触发次数信息（仅当有次数限制时显示）
                if (Props.maxTriggerCount > 0)
                {
                    // 显示格式: 当前次数/最大次数（已失效）
                    bool isExhausted = triggerCount >= Props.maxTriggerCount;
                    string status = isExhausted ? "QING_DamageTrigger_Exhausted".Translate() : "";
                    sb.AppendLine("QING_DamageTrigger_TriggerCount".Translate(triggerCount, Props.maxTriggerCount, status));
                }
                
                // 允许的伤害类型（白名单）
                if (Props.allowedDamageTypes != null && Props.allowedDamageTypes.Count > 0)
                {
                    sb.AppendLine("QING_DamageTrigger_AllowedDamageTypes".Translate());
                    foreach (var damageType in Props.allowedDamageTypes)
                    {
                        sb.AppendLine("QING_DamageTrigger_DamageTypeItem".Translate(damageType?.label ?? damageType?.defName ?? "QING_Unknown"));
                    }
                }
                
                // 禁止的伤害类型（黑名单）
                if (Props.blockedDamageTypes != null && Props.blockedDamageTypes.Count > 0)
                {
                    sb.AppendLine("QING_DamageTrigger_BlockedDamageTypes".Translate());
                    foreach (var damageType in Props.blockedDamageTypes)
                    {
                        sb.AppendLine("QING_DamageTrigger_DamageTypeItem".Translate(damageType?.label ?? damageType?.defName ?? "QING_Unknown"));
                    }
                }
                
                // 获得状态列表
                if (Props.hediffsToAdd != null && Props.hediffsToAdd.Count > 0)
                {
                    sb.AppendLine("QING_DamageTrigger_HediffsToAdd".Translate(Props.hediffsToAdd.Count));
                    foreach (var hediffConfig in Props.hediffsToAdd)
                    {
                        string durationInfo = "";
                        if (hediffConfig.durationTicks > 0)
                        {
                            float durationSeconds = hediffConfig.durationTicks / 60f;
                            durationInfo = $" ({durationSeconds:F1}s)";
                        }
                        sb.AppendLine("QING_DamageTrigger_HediffItem".Translate((hediffConfig.hediffDef?.label ?? hediffConfig.hediffDef?.defName ?? "QING_Unknown") + durationInfo));
                    }
                }
                
                return sb.ToString().TrimEndNewlines();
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
                    sb.AppendLine($"  冷却: 就绪");
                }
            }
            
            if (Props.maxDamageThreshold > 0)
            {
                sb.AppendLine($"  伤害阈值: {Props.minDamageThreshold} - {Props.maxDamageThreshold}");
            }
            else
            {
                sb.AppendLine($"  伤害阈值: {Props.minDamageThreshold}+");
            }
            
            if (Props.allowedDamageTypes != null && Props.allowedDamageTypes.Count > 0)
            {
                sb.AppendLine($"  允许伤害类型: {string.Join(", ", Props.allowedDamageTypes.Select(d => d.label))}");
            }
            
            if (Props.blockedDamageTypes != null && Props.blockedDamageTypes.Count > 0)
            {
                sb.AppendLine($"  禁止伤害类型: {string.Join(", ", Props.blockedDamageTypes.Select(d => d.label))}");
            }
            
            if (Props.hediffsToAdd != null && Props.hediffsToAdd.Count > 0)
            {
                sb.AppendLine($"  获得状态 ({Props.hediffsToAdd.Count}):");
                foreach (var hediffConfig in Props.hediffsToAdd)
                {
                    string durationInfo = "";
                    if (hediffConfig.durationTicks > 0)
                    {
                        durationInfo = $", 持续: {hediffConfig.durationTicks} ticks";
                        if (hediffConfig.durationPerDamage > 0)
                        {
                            durationInfo += $" + {hediffConfig.durationPerDamage} × 伤害";
                        }
                    }
                    else if (hediffConfig.durationPerDamage > 0)
                    {
                        durationInfo = $", 持续: {hediffConfig.durationPerDamage} × 伤害";
                    }
                    sb.AppendLine($"    - {hediffConfig.hediffDef?.label ?? hediffConfig.hediffDef?.defName ?? "未知"} (严重度: {hediffConfig.severityToAdd}, 堆叠: {hediffConfig.stackMode}{durationInfo})");
                }
            }
            
            if (Props.hediffsToRemove != null && Props.hediffsToRemove.Count > 0)
            {
                sb.AppendLine($"  移除状态 ({Props.hediffsToRemove.Count}):");
                foreach (var hediffDef in Props.hediffsToRemove)
                {
                    sb.AppendLine($"    - {hediffDef?.label ?? hediffDef?.defName ?? "未知"}");
                }
            }
            
            if (Props.abilitiesToGive != null && Props.abilitiesToGive.Count > 0)
            {
                sb.AppendLine($"  获得能力 ({Props.abilitiesToGive.Count}):");
                foreach (var abilityDef in Props.abilitiesToGive)
                {
                    sb.AppendLine($"    - {abilityDef?.label ?? abilityDef?.defName ?? "未知"}");
                }
            }
            
            if (Props.soundOnTrigger != null)
            {
                sb.AppendLine($"  触发音效: {Props.soundOnTrigger.label}");
            }
            
            if (Props.durationBonusHediff != null)
            {
                sb.AppendLine($"  时间增强: {Props.durationBonusHediff?.label ?? Props.durationBonusHediff?.defName ?? "未知"} (+{Props.durationBonusPerSeverity} ticks/严重度)");
            }
            
            return sb.ToString().TrimEnd();
        }
    }

    public enum StackMode
    {
        Refresh,
        Accumulate,
        Reset
    }

    public class HediffToAddConfig
    {
        public HediffDef hediffDef;
        public float severityToAdd = 1f;
        public int durationTicks = 0;
        public float durationPerDamage = 0f;
        public StackMode stackMode = StackMode.Refresh;
    }
}
