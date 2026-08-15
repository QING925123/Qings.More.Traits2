using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    public static class QING_TraitRewardExecutor
    {
        #region ==================== 通用奖励执行入口 ====================

        /// <summary>
        /// 简化版奖励执行入口：健康状态组件专用，只需要selfPawn即可
        /// organizer默认=self，map自动从pawn获取
        /// </summary>
        /// <param name="rewards">奖励配置列表</param>
        /// <param name="selfPawn">自身Pawn（作为traitHolder和organizer）</param>
        /// <param name="damageAmount">可选：上下文实际伤害量（伤害触发器传入，用于hediffDurationPerDamage计算；其余场景传0或省略即可）</param>
        public static void ExecuteRewardListSimple(List<TraitRewardConfig> rewards, Pawn selfPawn, float damageAmount = 0f)
        {
            if (rewards == null || selfPawn == null) return;
            Map map = selfPawn.Spawned ? selfPawn.MapHeld : null;
            ExecuteRewardList(rewards, selfPawn, selfPawn, map, damageAmount);
        }

        /// <summary>
        /// 通用奖励执行入口：按顺序执行奖励列表中的所有奖励
        /// </summary>
        /// <param name="rewards">奖励配置列表</param>
        /// <param name="traitHolder">特性持有pawn</param>
        /// <param name="organizer">组织/发起者pawn</param>
        /// <param name="map">地图实例</param>
        /// <param name="damageAmount">可选：上下文实际伤害量（伤害触发器专属；其余场景传0即可）</param>
        public static void ExecuteRewardList(List<TraitRewardConfig> rewards, Pawn traitHolder, Pawn organizer, Map map, float damageAmount = 0f)
        {
            if (rewards == null) return;

            foreach (var reward in rewards)
            {
                if (reward == null || !reward.IsValid) continue;

                try
                {
                    switch (reward.rewardType)
                    {
                        case TraitRewardType.Hediff:
                            if (reward.target == TraitRewardTarget.None) break;
                            var targets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHediffReward(reward, targets, traitHolder, damageAmount);
                            break;

                        case TraitRewardType.Mood:
                            if (reward.target == TraitRewardTarget.None) break;
                            var moodTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteMoodReward(reward, moodTargets);
                            break;

                        case TraitRewardType.SpawnItem:
                            ExecuteSpawnItemReward(reward, traitHolder, organizer, map);
                            break;

                        case TraitRewardType.Incident:
                            ExecuteIncidentReward(reward, map);
                            break;

                        case TraitRewardType.DevelopmentPoints:
                            ExecuteDevelopmentPointsReward(reward, traitHolder);
                            break;

                        case TraitRewardType.SkillBoost:
                            var skillTargets = reward.target == TraitRewardTarget.None
                                ? []
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteSkillBoostReward(reward, skillTargets);
                            break;

                        case TraitRewardType.AnomalyResearch:
                            ExecuteAnomalyResearchReward(reward, traitHolder);
                            break;

                        case TraitRewardType.PlantMatureAll:
                            ExecutePlantMatureAllReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.FactionGoodwill:
                            ExecuteFactionGoodwillReward(reward);
                            break;

                        case TraitRewardType.AbilityCooldownRefresh:
                            ExecuteAbilityCooldownRefreshReward(traitHolder);
                            break;

                        case TraitRewardType.PsyfocusRestore:
                            ExecutePsyfocusRestoreReward(traitHolder);
                            break;

                        case TraitRewardType.Custom:
                            ExecuteCustomReward(reward, traitHolder);
                            break;

                        // ===== 健康状态组件扩展奖励类型分支 =====
                        case TraitRewardType.HediffRemove:
                            if (reward.target == TraitRewardTarget.None) break;
                            var removeTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHediffRemoveReward(reward, removeTargets);
                            break;

                        case TraitRewardType.Explosion:
                            ExecuteExplosionReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.AbilityGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var abilityTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteAbilityGiveReward(reward, abilityTargets);
                            break;

                        case TraitRewardType.SoundPlay:
                            ExecuteSoundPlayReward(reward, traitHolder);
                            break;

                        case TraitRewardType.VisualEffect:
                            ExecuteVisualEffectReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.HediffInRadius:
                            ExecuteHediffInRadiusReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.MoodInRadius:
                            ExecuteMoodInRadiusReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.Heal:
                            if (reward.target == TraitRewardTarget.None) break;
                            var healTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHealReward(reward, healTargets);
                            break;

                        case TraitRewardType.HemogenGain:
                            if (reward.target == TraitRewardTarget.None) break;
                            var hemoTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHemogenGainReward(reward, hemoTargets);
                            break;

                        // ===== 事件计数器扩展奖励类型分支 =====
                        case TraitRewardType.TraitGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var traitTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteTraitGiveReward(reward, traitTargets);
                            break;

                        case TraitRewardType.TraitRemove:
                            if (reward.target == TraitRewardTarget.None) break;
                            var traitRemoveTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteTraitRemoveReward(reward, traitRemoveTargets);
                            break;

                        case TraitRewardType.GeneGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var geneTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteGeneGiveReward(reward, geneTargets);
                            break;

                        case TraitRewardType.GeneRandom:
                            if (reward.target == TraitRewardTarget.None) break;
                            var geneRandomTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteGeneRandomReward(reward, geneRandomTargets);
                            break;

                        case TraitRewardType.Weather:
                            ExecuteWeatherReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.WeaponUpgrade:
                            ExecuteWeaponUpgradeReward(reward, traitHolder);
                            break;

                        case TraitRewardType.NextStage:
                            ExecuteNextStageReward(reward, traitHolder);
                            break;

                        // ===== 周期性效果组件扩展奖励类型 =====
                        case TraitRewardType.Inspiration:
                            if (reward.target == TraitRewardTarget.None) break;
                            var inspTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteInspirationReward(reward, inspTargets);
                            break;

                        case TraitRewardType.Honor:
                            if (reward.target == TraitRewardTarget.None) break;
                            var honorTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHonorReward(reward, honorTargets);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[QING_Traits] 奖励执行异常 (类型: {reward.rewardType}): {ex.Message}\n{ex.StackTrace}");
                }
            }
        }

        /// <summary>
        /// 带完整参与者列表的奖励执行重载
        /// 当 target=AllParticipants 时，使用传入的 participants 列表而非默认推断
        /// </summary>
        public static void ExecuteRewardListWithParticipants(
            List<TraitRewardConfig> rewards,
            Pawn traitHolder,
            Pawn organizer,
            Map map,
            List<Pawn> ritualParticipants)
        {
            if (rewards == null) return;

            foreach (var reward in rewards)
            {
                if (reward == null || !reward.IsValid) continue;

                try
                {
                    switch (reward.rewardType)
                    {
                        case TraitRewardType.Hediff:
                            if (reward.target == TraitRewardTarget.None) break;
                            var targets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHediffReward(reward, targets);
                            break;

                        case TraitRewardType.Mood:
                            if (reward.target == TraitRewardTarget.None) break;
                            var moodTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteMoodReward(reward, moodTargets);
                            break;

                        case TraitRewardType.SpawnItem:
                            ExecuteSpawnItemReward(reward, traitHolder, organizer, map);
                            break;

                        case TraitRewardType.Incident:
                            ExecuteIncidentReward(reward, map);
                            break;

                        case TraitRewardType.DevelopmentPoints:
                            ExecuteDevelopmentPointsReward(reward, traitHolder);
                            break;

                        case TraitRewardType.SkillBoost:
                            var skillTargets = reward.target == TraitRewardTarget.None
                                ? []
                                : (reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                    ? ritualParticipants
                                    : ResolveTargets(reward.target, traitHolder, organizer, map,
                                        reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                        reward.affectOrganicsOnly, reward.affectIncludeSelf));
                            ExecuteSkillBoostReward(reward, skillTargets);
                            break;

                        case TraitRewardType.AnomalyResearch:
                            ExecuteAnomalyResearchReward(reward, traitHolder);
                            break;

                        case TraitRewardType.PlantMatureAll:
                            ExecutePlantMatureAllReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.FactionGoodwill:
                            ExecuteFactionGoodwillReward(reward);
                            break;

                        case TraitRewardType.AbilityCooldownRefresh:
                            ExecuteAbilityCooldownRefreshReward(traitHolder);
                            break;

                        case TraitRewardType.PsyfocusRestore:
                            ExecutePsyfocusRestoreReward(traitHolder);
                            break;

                        case TraitRewardType.Custom:
                            ExecuteCustomReward(reward, traitHolder);
                            break;

                        // ===== 健康状态组件扩展奖励类型分支 =====
                        case TraitRewardType.HediffRemove:
                            if (reward.target == TraitRewardTarget.None) break;
                            var removeTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHediffRemoveReward(reward, removeTargets);
                            break;

                        case TraitRewardType.Explosion:
                            ExecuteExplosionReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.AbilityGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var abilityTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteAbilityGiveReward(reward, abilityTargets);
                            break;

                        case TraitRewardType.SoundPlay:
                            ExecuteSoundPlayReward(reward, traitHolder);
                            break;

                        case TraitRewardType.VisualEffect:
                            ExecuteVisualEffectReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.HediffInRadius:
                            ExecuteHediffInRadiusReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.MoodInRadius:
                            ExecuteMoodInRadiusReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.Heal:
                            if (reward.target == TraitRewardTarget.None) break;
                            var healTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHealReward(reward, healTargets);
                            break;

                        case TraitRewardType.HemogenGain:
                            if (reward.target == TraitRewardTarget.None) break;
                            var hemoTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHemogenGainReward(reward, hemoTargets);
                            break;

                        // ===== 事件计数器扩展奖励类型分支 =====
                        case TraitRewardType.TraitGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var traitTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteTraitGiveReward(reward, traitTargets);
                            break;

                        case TraitRewardType.TraitRemove:
                            if (reward.target == TraitRewardTarget.None) break;
                            var traitRemoveTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteTraitRemoveReward(reward, traitRemoveTargets);
                            break;

                        case TraitRewardType.GeneGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var geneTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteGeneGiveReward(reward, geneTargets);
                            break;

                        case TraitRewardType.GeneRandom:
                            if (reward.target == TraitRewardTarget.None) break;
                            var geneRandomTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map,
                                    reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteGeneRandomReward(reward, geneRandomTargets);
                            break;

                        case TraitRewardType.Weather:
                            ExecuteWeatherReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.WeaponUpgrade:
                            ExecuteWeaponUpgradeReward(reward, traitHolder);
                            break;

                        case TraitRewardType.NextStage:
                            ExecuteNextStageReward(reward, traitHolder);
                            break;

                        // ===== 周期性效果组件扩展奖励类型 =====
                        case TraitRewardType.Inspiration:
                            if (reward.target == TraitRewardTarget.None) break;
                            var inspTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteInspirationReward(reward, inspTargets);
                            break;

                        case TraitRewardType.Honor:
                            if (reward.target == TraitRewardTarget.None) break;
                            var honorTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf);
                            ExecuteHonorReward(reward, honorTargets);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[QING_Traits] 奖励执行异常 (类型: {reward.rewardType}): {ex.Message}\n{ex.StackTrace}");
                }
            }
        }

        #endregion

        #region ==================== 各类型奖励实现 ====================

        /// <summary>
        /// Hediff 奖励：给目标施加 Hediff（支持 StackMode/动态时长/伤害增量/参考Hediff延长）
        /// 【默认向后兼容】：旧代码（hediffDuration=hediffDurationPerDamage=hediffDurationBonusHediff=null ， hediffStackMode=Refresh 默认）和原版行为完全一致
        /// 【伤害触发器专属扩展】：traitHolderRef + damageAmount 用于计算 durationPerDamage / durationBonusPerSeverity
        /// </summary>
        private static void ExecuteHediffReward(TraitRewardConfig reward, List<Pawn> targets, Pawn traitHolderRef = null, float damageAmount = 0f)
        {
            if (reward.hediffDef == null || targets == null) return;

            // ===== 目标身体部位解析（事件计数器专属；null=全身） =====
            BodyPartRecord targetBodyPart = null;
            if (reward.hediffTargetBodyPart != null && targets.Count > 0)
            {
                // 用第一个活着的目标解析 BodyPartRecord（身体结构同种族内一致）
                foreach (var firstAlive in targets)
                {
                    if (firstAlive == null || firstAlive.Dead || firstAlive.RaceProps?.body == null) continue;
                    targetBodyPart = firstAlive.RaceProps.body.AllParts.FirstOrDefault(p => p.def == reward.hediffTargetBodyPart);
                    break;
                }
            }

            // ===== 动态时长计算（伤害触发器专属，其余场景默认0不会产生附加） =====
            int bonusDurationPerDamageTicks = 0;
            int bonusDurationFromRefHediff = 0;
            if (damageAmount > 0f && reward.hediffDurationPerDamage > 0f)
            {
                bonusDurationPerDamageTicks = Mathf.RoundToInt(damageAmount * reward.hediffDurationPerDamage);
            }
            if (traitHolderRef != null && reward.hediffDurationBonusHediff != null && reward.hediffDurationBonusPerSeverity > 0f)
            {
                Hediff bonusHediff = traitHolderRef.health?.hediffSet?.GetFirstHediffOfDef(reward.hediffDurationBonusHediff);
                if (bonusHediff != null)
                {
                    bonusDurationFromRefHediff = Mathf.RoundToInt(bonusHediff.Severity * reward.hediffDurationBonusPerSeverity);
                }
            }

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.health == null) continue;

                // 查找已有同名Hediff（按BodyPart过滤：配置了部位则要求匹配该部位）
                Hediff existingHediff = null;
                foreach (var h in target.health.hediffSet.hediffs)
                {
                    if (h.def == reward.hediffDef && (targetBodyPart == null || h.Part == targetBodyPart))
                    {
                        existingHediff = h;
                        break;
                    }
                }

                // ===== 【事件计数器兼容】先移除同名再新建（与原版 removeOldHediff=true 行为一致） =====
                if (reward.hediffRemoveOldHediff)
                {
                    var oldToRemove = target.health.hediffSet.hediffs
                        .Where(h => h.def == reward.hediffDef && (targetBodyPart == null || h.Part == targetBodyPart))
                        .ToList();
                    foreach (var old in oldToRemove)
                    {
                        target.health.RemoveHediff(old);
                    }
                    existingHediff = null; // 已清空，走新建分支
                }

                // 计算最终持续时间（仅对配置了 hediffDuration 的 HediffComp_Disappears 生效）
                int baseDuration = reward.hediffDuration > 0 ? reward.hediffDuration : 0;
                int finalDurationTicks = baseDuration;
                if (baseDuration > 0)
                {
                    finalDurationTicks += bonusDurationPerDamageTicks + bonusDurationFromRefHediff;
                }

                // ---- StackMode 三态处理（与旧伤害触发器 AddHediff 等价；removeOldHediff=true 时已跳过） ----
                if (existingHediff != null)
                {
                    switch (reward.hediffStackMode)
                    {
                        case HediffStackMode.Refresh:
                            // 重置严重度 + 重置持续时间
                            if (reward.hediffSeverity >= 0f)
                                existingHediff.Severity = reward.hediffSeverity;
                            if (finalDurationTicks > 0 && existingHediff is HediffWithComps hwc)
                            {
                                var disappears = hwc.TryGetComp<HediffComp_Disappears>();
                                if (disappears != null) disappears.ticksToDisappear = finalDurationTicks;
                            }
                            break;

                        case HediffStackMode.Accumulate:
                            // 严重度叠加；持续时间保持原样（与原版一致）
                            if (reward.hediffSeverity >= 0f)
                                existingHediff.Severity += reward.hediffSeverity;
                            break;

                        case HediffStackMode.Reset:
                            // 只重置持续时间，不碰严重度
                            if (finalDurationTicks > 0 && existingHediff is HediffWithComps hwcReset)
                            {
                                var disappears = hwcReset.TryGetComp<HediffComp_Disappears>();
                                if (disappears != null) disappears.ticksToDisappear = finalDurationTicks;
                            }
                            break;
                    }
                    continue;
                }

                // ---- 没有已有Hediff（或已先删后建），新建 ----
                Hediff newHediff = HediffMaker.MakeHediff(reward.hediffDef, target, targetBodyPart);

                if (reward.hediffSeverity >= 0f)
                    newHediff.Severity = reward.hediffSeverity;

                if (finalDurationTicks > 0 && newHediff is HediffWithComps newHwc)
                {
                    var compDisappears = newHwc.TryGetComp<HediffComp_Disappears>();
                    if (compDisappears != null)
                        compDisappears.ticksToDisappear = finalDurationTicks;
                }

                target.health.AddHediff(newHediff);
            }
        }

        private static void ExecuteMoodReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (string.IsNullOrEmpty(reward.thoughtDef) || targets == null) return;

            ThoughtDef thoughtDef = DefDatabase<ThoughtDef>.GetNamedSilentFail(reward.thoughtDef);
            if (thoughtDef == null)
            {
                LogUtil.Warning($"[QING_Traits] 未找到 ThoughtDef: {reward.thoughtDef}");
                return;
            }

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.needs?.mood == null) continue;

                Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(thoughtDef);
                thought.moodPowerFactor = reward.moodMultiplier;

                target.needs.mood.thoughts.memories.TryGainMemory(thought);
            }
        }

        private static void ExecuteSpawnItemReward(TraitRewardConfig reward, Pawn traitHolder, Pawn organizer, Map map)
        {
            if (reward.thingDef == null || map == null) return;

            Pawn nearPawn = reward.spawnPosition switch
            {
                ItemSpawnPosition.NearOrganizer => organizer,
                ItemSpawnPosition.NearTraitHolder => traitHolder,
                ItemSpawnPosition.RandomColonyMap => null,
                _ => traitHolder
            };

            IntVec3 spawnCell;
            bool foundCell = false;

            if (nearPawn != null && nearPawn.Spawned && nearPawn.Map == map)
            {
                foundCell = CellFinder.TryFindRandomCellNear(
                    nearPawn.Position,
                    map,
                    5,
                    c => c.Walkable(map) && !c.Filled(map),
                    out spawnCell);
            }
            else
            {
                spawnCell = DropCellFinder.TradeDropSpot(map);
                foundCell = true;
            }

            // 【修复】先创建一个测试实例判断该物品是否可堆叠
            // 原因：Book 等不可堆叠物品使用 CanStackWith 返回 false，若一次性设置 stackCount>1，
            //       GenDrop 内部会自动 SplitOff 分裂，但分裂出的新实例不会再走 PostQualitySet → GenerateBook，
            //       导致除了第一本外其余书籍 title=null（空白书）。
            Thing probe = ThingMaker.MakeThing(reward.thingDef);
            bool canStack = probe.CanStackWith(probe);

            if (canStack)
            {
                // 可堆叠物品：保持原逻辑（一次性设置 stackCount）
                Thing thing = probe;
                thing.stackCount = reward.stackCount;
                InitializeBookContent(thing, reward.quality);
                ApplySpawnItemOverrides(thing, reward);
                GenDrop.TryDropSpawn(
                    thing,
                    spawnCell,
                    map,
                    ThingPlaceMode.Near,
                    out _);
            }
            else
            {
                // 不可堆叠物品（如 Book、武器、装备等）：循环创建 N 个独立 Thing，
                // 保证每个实例都经过 InitializeBookContent → SetQuality → GenerateBook，
                // 从而每本书都有独立的随机书名和描述。
                int count = Math.Max(1, reward.stackCount);
                for (int i = 0; i < count; i++)
                {
                    Thing thing = ThingMaker.MakeThing(reward.thingDef);
                    InitializeBookContent(thing, reward.quality);
                    ApplySpawnItemOverrides(thing, reward);
                    GenDrop.TryDropSpawn(
                        thing,
                        spawnCell,
                        map,
                        ThingPlaceMode.Near,
                        out _);
                }
            }
        }

        /// <summary>
        /// 物品额外属性覆盖（事件计数器 itemRewards.quality/hitPoints 支持）
        /// spawnItemQualityOverride / spawnItemHitPointsOverride 配置时生效，未配置则不改动物品
        /// </summary>
        private static void ApplySpawnItemOverrides(Thing thing, TraitRewardConfig reward)
        {
            if (thing == null) return;

            if (reward.spawnItemQualityOverride.HasValue)
            {
                var compQuality = thing.TryGetComp<CompQuality>();
                compQuality?.SetQuality(reward.spawnItemQualityOverride.Value, ArtGenerationContext.Colony);
            }

            if (reward.spawnItemHitPointsOverride.HasValue)
            {
                thing.HitPoints = reward.spawnItemHitPointsOverride.Value;
            }
        }

        private static void InitializeBookContent(Thing thing, QualityCategory quality)
        {
            if (thing is Book book && book.HasComp<CompQuality>())
            {
                book.GetComp<CompQuality>().SetQuality(quality, ArtGenerationContext.Colony);
            }
        }

        private static void ExecuteIncidentReward(TraitRewardConfig reward, Map map)
        {
            if (map == null || string.IsNullOrEmpty(reward.incidentDef)) return;

            // P0修复：改用联机兼容的确定性随机判定。这里优先用地图第一个殖民者作为稳定pawn上下文（找不到则为null，退化为tick+context仍然跨端一致）
            Pawn stablePawn = map?.mapPawns?.FreeColonists?.FirstOrDefault();
            if (!MPSafeRandom.Chance(reward.incidentChance, stablePawn, "RewardIncident_" + reward.incidentDef)) return;

            IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(reward.incidentDef);
            if (incident == null)
            {
                LogUtil.Warning($"[QING_Traits] 未找到 IncidentDef: {reward.incidentDef}");
                return;
            }

            IncidentParms incidentParms;
            if (reward.incidentParms != null)
            {
                // 事件计数器兼容：使用配置的自定义参数，并强制修正目标地图/强制标记
                incidentParms = reward.incidentParms;
                incidentParms.target = map;
                incidentParms.forced = true;
            }
            else
            {
                IncidentCategoryDef categoryDef = null;
                if (!string.IsNullOrEmpty(reward.incidentCategory))
                {
                    categoryDef = DefDatabase<IncidentCategoryDef>.GetNamedSilentFail(reward.incidentCategory);
                }
                categoryDef ??= IncidentCategoryDefOf.ThreatSmall;

                incidentParms = StorytellerUtility.DefaultParmsNow(categoryDef, map);
            }

            // 周期性效果组件：显式配置点数时覆盖 parms.points（-1=不覆盖，沿用 storyteller 默认）
            if (reward.incidentPoints > 0f)
            {
                incidentParms.points = reward.incidentPoints;
            }

            Find.Storyteller.TryFire(new FiringIncident(incident, null, incidentParms));
        }

        private static void ExecuteDevelopmentPointsReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (!ModsConfig.IdeologyActive) return;
            if (traitHolder == null || traitHolder.ideo == null) return;

            Ideo ideo = traitHolder.ideo.Ideo;
            if (ideo == null) return;

            bool isFluid = false;
            foreach (var f in typeof(Ideo).GetFields(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic))
            {
                if (f.Name.Equals("fluid", StringComparison.OrdinalIgnoreCase))
                {
                    isFluid = (bool)f.GetValue(ideo);
                    break;
                }
            }
            if (!isFluid) return;

            try
            {
                object developmentObj = null;
                foreach (var f in typeof(Ideo).GetFields(
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic))
                {
                    if (f.Name.Equals("development", StringComparison.OrdinalIgnoreCase))
                    {
                        developmentObj = f.GetValue(ideo);
                        break;
                    }
                }

                if (developmentObj == null)
                {
                    LogUtil.Warning("[QING_Traits] 无法找到 Ideo.development 字段");
                    return;
                }

                Type devType = developmentObj.GetType();
                System.Reflection.FieldInfo pointsField = null;
                System.Reflection.FieldInfo reformCountField = null;

                foreach (var f in devType.GetFields(
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic))
                {
                    if (f.Name.Equals("points", StringComparison.OrdinalIgnoreCase))
                        pointsField = f;
                    if (f.Name.Equals("reformCount", StringComparison.OrdinalIgnoreCase))
                        reformCountField = f;
                }

                if (pointsField == null)
                {
                    LogUtil.Warning("[QING_Traits] 无法找到 development.points 字段");
                    return;
                }

                int oldPoints = (int)pointsField.GetValue(developmentObj);
                int reformCount = reformCountField != null ? (int)reformCountField.GetValue(developmentObj) : 0;

                int pointsNeededForReform = Math.Min(10 + 2 * reformCount, 20);
                int newPoints = Math.Min(oldPoints + reward.developmentPoints, pointsNeededForReform);
                bool canReform = newPoints >= pointsNeededForReform;

                pointsField.SetValue(developmentObj, newPoints);

                LogUtil.Message($"[QING_Traits] 发展点数变化: {oldPoints} → {newPoints} (+{reward.developmentPoints}) | " +
                           $"文化: {ideo.name} | 改革所需: {pointsNeededForReform} | 可改革: {canReform}");

                if (canReform)
                {
                    string letterTitle = "LetterLabelReformIdeo".Translate();
                    string letterText = "LetterTextReformIdeo".Translate(ideo.name);

                    Find.LetterStack.ReceiveLetter(letterTitle, letterText,
                        LetterDefOf.PositiveEvent, (LookTargets)null);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 发展点数奖励执行异常: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private static void ExecuteSkillBoostReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (targets == null || targets.Count == 0) return;

            int amount = reward.skillBoostAmount;
            if (amount == 0) return;

            // 事件计数器兼容：skillIsExperience=true 时 amount 当作经验值（Learn direct），否则当作等级（Level +=）
            bool asExperience = reward.skillIsExperience;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.skills == null) continue;

                IEnumerable<SkillDef> skillsToModify;

                if (reward.targetSkills != null && reward.targetSkills.Count > 0)
                {
                    skillsToModify = reward.targetSkills
                        .Select(defName => DefDatabase<SkillDef>.GetNamedSilentFail(defName))
                        .Where(def => def != null);
                }
                else
                {
                    skillsToModify = DefDatabase<SkillDef>.AllDefsListForReading;
                }

                foreach (var skillDef in skillsToModify)
                {
                    try
                    {
                        SkillRecord skill = target.skills.GetSkill(skillDef);
                        if (skill != null)
                        {
                            if (asExperience)
                            {
                                // 经验模式（事件计数器原版 GiveSkillRewards 的 skill.Learn(exp, direct:true)）
                                skill.Learn(amount, direct: true);
                                LogUtil.Message($"[QING_Traits] 技能经验: {target.LabelShort} - {skillDef.label} +{amount}");
                            }
                            else
                            {
                                int oldLevel = skill.Level;
                                skill.Level += amount;

                                if (skill.Level > 20)
                                    skill.Level = 20;
                                else if (skill.Level < 0)
                                    skill.Level = 0;

                                if (oldLevel != skill.Level)
                                {
                                    LogUtil.Message($"[QING_Traits] 技能提升: {target.LabelShort} - {skillDef.label} " +
                                              $"{oldLevel} → {skill.Level} (+{amount})");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Warning($"[QING_Traits] 技能提升异常 ({skillDef?.defName ?? "unknown"}): {ex.Message}");
                    }
                }

                MoteMaker.MakeAttachedOverlay(target, DefDatabase<ThingDef>.GetNamedSilentFail("Mote_ResurrectFlash"), Vector3.zero);
            }
        }

        private static void ExecuteAnomalyResearchReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (!ModsConfig.AnomalyActive)
            {
                LogUtil.Warning("[QING_Traits] 异常研究点数奖励执行失败：Anomaly DLC 未激活！");
                return;
            }

            float amount = reward.anomalyResearchAmount;
            if (amount == 0) return;
            string categoryKey = reward.knowledgeCategory?.Trim().ToLowerInvariant();
            KnowledgeCategoryDef categoryDef = categoryKey switch
            {
                "advanced" => KnowledgeCategoryDefOf.Advanced,
                _ => KnowledgeCategoryDefOf.Basic,
            };
            try
            {
                Find.ResearchManager.ApplyKnowledge(categoryDef, amount);

                string categoryName = categoryDef.label.CapitalizeFirst();
                LogUtil.Message($"[QING_Traits] 异常研究点数: +{amount} {categoryName}" +
                          (traitHolder != null ? $" (来源: {traitHolder.LabelShort})" : ""));

                if (traitHolder != null)
                {
                    Messages.Message(
                        $"QING_AnomalyResearch".Translate(traitHolder.LabelShort, amount.ToString("0.#"), categoryName),
                        traitHolder,
                        MessageTypeDefOf.PositiveEvent);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 异常研究点数奖励执行异常: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private static void ExecutePlantMatureAllReward(TraitRewardConfig reward, Pawn traitHolder, Map map)
        {
            if (map == null)
            {
                LogUtil.Warning("[QING_Traits] 植物催熟奖励执行失败：地图为空！");
                return;
            }

            float growthAmount = reward.growthAmount;
            if (growthAmount <= 0) return;

            IntVec3 center;
            if (reward.centerOnSacrifice && traitHolder != null && traitHolder.Position.IsValid)
            {
                center = traitHolder.Position;
            }
            else
            {
                center = map.Center;
            }

            float radius = reward.radius;

            if (radius > 0f)
            {
                MaturePlantsInRadius(map, center, radius, growthAmount, traitHolder);
                return;
            }

            MaturePlantsFullMap(map, growthAmount, traitHolder);
        }

        private static void MaturePlantsInRadius(Map map, IntVec3 center, float radius, float growthAmount, Pawn traitHolder)
        {
            int maturedCount = 0;
            int totalCount = 0;
            int radiusInt = Mathf.CeilToInt(radius);

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radiusInt, true))
            {
                if (!cell.InBounds(map)) continue;

                List<Thing> thingsAtCell = map.thingGrid.ThingsListAtFast(cell);
                for (int i = 0; i < thingsAtCell.Count; i++)
                {
                    if (thingsAtCell[i] is Plant plant && plant.Growth < 1f)
                    {
                        totalCount++;

                        float newGrowth = plant.Growth + growthAmount;
                        if (newGrowth > 1f)
                        {
                            newGrowth = 1f;
                            maturedCount++;
                        }

                        float growthDelta = newGrowth - plant.Growth;
                        if (growthDelta > 0)
                        {
                            int ageToAdd = (int)(growthDelta * plant.def.plant.growDays * 60000f);
                            plant.Age += ageToAdd;
                            plant.Growth = newGrowth;
                        }

                        map.mapDrawer.SectionAt(cell).RegenerateAllLayers();
                    }
                }
            }

            LogUtil.Message($"[QING_Traits] 植物催熟(半径{radius}格): 处理 {totalCount} 株植物，{maturedCount} 株完全成熟" +
                      (traitHolder != null ? $" (来源: {traitHolder.LabelShort})" : ""));

            if (traitHolder != null && totalCount > 0)
            {
                Messages.Message(
                    "QING_PlantMatureAll_Message".Translate(traitHolder.LabelShort, totalCount.ToString(), maturedCount.ToString()),
                    traitHolder,
                    MessageTypeDefOf.PositiveEvent);
            }
        }

        private static void MaturePlantsFullMap(Map map, float growthAmount, Pawn traitHolder)
        {
            List<Thing> plants = map.listerThings.ThingsInGroup(ThingRequestGroup.Plant);
            int maturedCount = 0;
            int totalCount = 0;

            for (int i = 0; i < plants.Count; i++)
            {
                if (plants[i] is Plant plant && plant.Growth < 1f)
                {
                    totalCount++;

                    float newGrowth = plant.Growth + growthAmount;
                    if (newGrowth > 1f)
                    {
                        newGrowth = 1f;
                        maturedCount++;
                    }

                    float growthDelta = newGrowth - plant.Growth;
                    if (growthDelta > 0)
                    {
                        int ageToAdd = (int)(growthDelta * plant.def.plant.growDays * 60000f);
                        plant.Age += ageToAdd;
                        plant.Growth = newGrowth;
                    }
                }
            }

            for (int i = 0; i < plants.Count; i++)
            {
                if (plants[i] is Plant plant2 && plant2.Spawned)
                {
                    map.mapDrawer.SectionAt(plant2.Position).RegenerateAllLayers();
                }
            }

            LogUtil.Message($"[QING_Traits] 植物催熟(全图): 处理 {totalCount} 株植物，{maturedCount} 株完全成熟" +
                      (traitHolder != null ? $" (来源: {traitHolder.LabelShort})" : ""));

            if (traitHolder != null && totalCount > 0)
            {
                Messages.Message(
                    "QING_PlantMatureAll_Message".Translate(traitHolder.LabelShort, totalCount.ToString(), maturedCount.ToString()),
                    traitHolder,
                    MessageTypeDefOf.PositiveEvent);
            }
        }

        private static void ExecuteFactionGoodwillReward(TraitRewardConfig reward)
        {
            int goodwillChange = reward.factionGoodwillChange;
            if (goodwillChange == 0) return;

            Faction playerFaction = Faction.OfPlayer;
            if (playerFaction == null) return;

            int affectedCount = 0;

            foreach (Faction faction in Find.FactionManager.AllFactions)
            {
                if (faction == playerFaction) continue;
                if (faction.Hidden) continue;
                if (faction.temporary) continue;
                if (faction.defeated) continue;
                if (!faction.HasGoodwill) continue;
                if (reward.excludePermanentEnemy && faction.def.permanentEnemy) continue;

                bool success = playerFaction.TryAffectGoodwillWith(
                    faction,
                    goodwillChange,
                    canSendMessage: true,
                    canSendHostilityLetter: true,
                    HistoryEventDefOf.GaveGift
                );

                if (success) affectedCount++;
            }

            if (affectedCount > 0)
            {
                Messages.Message(
                    "QING_FactionGoodwill_Message".Translate(
                        affectedCount.ToString(),
                        (goodwillChange > 0 ? "+" : "") + goodwillChange.ToString()
                    ),
                    MessageTypeDefOf.PositiveEvent
                );
            }

            LogUtil.Message($"[QING_Traits] 阵营好感度变化: 影响 {affectedCount} 个阵营, 变化量 {goodwillChange}");
        }

        private static void ExecuteAbilityCooldownRefreshReward(Pawn traitHolder)
        {
            if (traitHolder == null || traitHolder.Dead || traitHolder.abilities == null) return;

            int refreshedCount = 0;
            foreach (Ability ability in traitHolder.abilities.AllAbilitiesForReading)
            {
                if (ability.CooldownTicksRemaining > 0)
                {
                    ability.StartCooldown(0);
                    refreshedCount++;
                }
            }

            if (refreshedCount > 0)
            {
                LogUtil.Message($"[QING_Traits] 技能冷却已刷新 (Pawn: {traitHolder.LabelShort}, 刷新数量: {refreshedCount})");
            }
        }

        private static void ExecutePsyfocusRestoreReward(Pawn traitHolder)
        {
            if (traitHolder == null || traitHolder.Dead || traitHolder.psychicEntropy == null) return;

            float currentPsyfocus = traitHolder.psychicEntropy.CurrentPsyfocus;
            float restoreAmount = 1f - currentPsyfocus;

            if (restoreAmount > 0f)
            {
                traitHolder.psychicEntropy.OffsetPsyfocusDirectly(restoreAmount);
                LogUtil.Message($"[QING_Traits] 精神力已恢复 (Pawn: {traitHolder.LabelShort}, 恢复量: {restoreAmount * 100f:F1}%)");
            }
        }

        private static void ExecuteCustomReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (string.IsNullOrEmpty(reward.customEffectId)) return;

            switch (reward.customEffectId)
            {
                case "QING_ConvertToRitualIdeo":
                    if (traitHolder?.ideo != null)
                    {
                        var allIdeos = Find.IdeoManager.IdeosListForReading;
                        var candidateIdeos = allIdeos.Where(i => i != traitHolder.ideo.Ideo).ToList();
                        if (candidateIdeos.Count > 0)
                        {
                            var newIdeo = candidateIdeos.RandomElement();

                            var ideoField = typeof(Pawn_IdeoTracker)
                                .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                                .FirstOrDefault(f => f.FieldType == typeof(Ideo));
                            ideoField?.SetValue(traitHolder.ideo, newIdeo);

                            var certaintyField = typeof(Pawn_IdeoTracker).GetField("certaintyInt",
                                System.Reflection.BindingFlags.Instance |
                                System.Reflection.BindingFlags.NonPublic);
                            certaintyField?.SetValue(traitHolder.ideo, 0.5f);
                        }
                    }
                    break;

                case "QING_GiveRandomInspiration":
                    if (traitHolder?.mindState?.inspirationHandler != null)
                    {
                        var randomInspiration = DefDatabase<InspirationDef>.AllDefsListForReading.RandomElement();
                        if (randomInspiration != null && !traitHolder.mindState.inspirationHandler.Inspired)
                        {
                            traitHolder.mindState.inspirationHandler.TryStartInspiration(randomInspiration, null, true);
                        }
                    }
                    break;

                // ==================== 护盾破裂专属效果 ====================

                case "QING_ExtinguishExplosion":
                    // 灭火泡沫爆炸：扑灭范围内火焰 + 生成泡沫污渍
                    ExecuteExtinguishExplosion(traitHolder, reward.radius > 0f ? reward.radius : 3f);
                    break;

                case "QING_SmokeExplosion":
                    // 致盲烟雾爆炸：释放遮蔽烟雾，干扰敌人瞄准
                    ExecuteSmokeExplosion(traitHolder, reward.radius > 0f ? reward.radius : 3f);
                    break;

                case "QING_EmpExplosion":
                    // EMP爆炸：瘫痪机械族与能量护盾
                    ExecuteEmpExplosion(traitHolder, reward.radius > 0f ? reward.radius : 3f);
                    break;
            }
        }

        #endregion

        #region ==================== 健康状态组件扩展奖励实现 ====================

        /// <summary>
        /// 触发灵感奖励：为目标触发指定灵感（周期性效果组件整合自周期赋予健康状态组件）
        /// 使用联机兼容的确定性概率判定，确保联机同步
        /// </summary>
        private static void ExecuteInspirationReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.inspirationDef == null || targets == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.mindState?.inspirationHandler == null) continue;

                // 已处于灵感状态则跳过（与旧 GiveHediff 的 TryStartInspiration 行为一致）
                if (target.mindState.inspirationHandler.Inspired) continue;

                // 使用联机兼容的确定性概率判断
                if (!MPSafeRandom.Chance(reward.inspirationChance, target, "InspirationReward")) continue;

                target.mindState.inspirationHandler.TryStartInspiration(reward.inspirationDef, null, true);
            }
        }

        /// <summary>
        /// 授予帝国荣誉奖励：为目标授予指定数量的帝国荣誉（周期性效果组件整合自通用生产组件）
        /// 需 Royalty DLC 激活
        /// </summary>
        private static void ExecuteHonorReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.honorPoints <= 0 || targets == null) return;

            if (!ModsConfig.RoyaltyActive)
            {
                LogUtil.Warning("[QING_Traits] 帝国荣誉奖励执行失败：Royalty DLC 未激活！");
                return;
            }

            Faction empire = Find.FactionManager.OfEmpire;
            if (empire == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.royalty == null) continue;

                try
                {
                    target.royalty.GainFavor(empire, reward.honorPoints);
                    LogUtil.Message($"[QING_Traits] 帝国荣誉: {target.LabelShort} +{reward.honorPoints}");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 帝国荣誉奖励异常 ({target?.LabelShort ?? "null"}): {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 移除指定Hediff奖励：从目标身上移除指定类型的健康状态
        /// </summary>
        private static void ExecuteHediffRemoveReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.hediffDefToRemove == null || targets == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.health?.hediffSet == null) continue;

                Hediff toRemove = target.health.hediffSet.GetFirstHediffOfDef(reward.hediffDefToRemove);
                if (toRemove != null)
                {
                    target.health.RemoveHediff(toRemove);
                }
            }
        }

        /// <summary>
        /// 通用爆炸奖励：在traitHolder位置触发爆炸（复用死亡效果管理器爆炸逻辑）
        /// 【注意】已放宽 Spawned 守卫：支持死亡场景（Spawned=false但PositionHeld仍有效）
        /// </summary>
        private static void ExecuteExplosionReward(TraitRewardConfig reward, Pawn traitHolder, Map map)
        {
            if (traitHolder == null || map == null) return;
            IntVec3 center = traitHolder.PositionHeld.IsValid ? traitHolder.PositionHeld : traitHolder.Position;
            if (!center.IsValid) return;
            if (reward.explosionRadius <= 0f) return;

            try
            {
                DamageDef dmgType = reward.explosionDamageType ?? DamageDefOf.Bomb;

                GenExplosion.DoExplosion(
                    center: center,
                    map: map,
                    radius: reward.explosionRadius,
                    damType: dmgType,
                    instigator: traitHolder,
                    damAmount: reward.explosionDamage,
                    armorPenetration: 0f,
                    explosionSound: reward.explosionSoundDef,
                    weapon: null,
                    projectile: null,
                    intendedTarget: null,
                    postExplosionSpawnThingDef: null,
                    postExplosionSpawnChance: 0f,
                    postExplosionSpawnThingCount: 0,
                    applyDamageToExplosionCellsNeighbors: false,
                    preExplosionSpawnThingDef: null,
                    preExplosionSpawnChance: 0f,
                    preExplosionSpawnThingCount: 0,
                    chanceToStartFire: reward.explosionFireChance,
                    damageFalloff: false
                );

                LogUtil.Message($"[QING_Traits] 奖励爆炸：位置 {center}, 半径 {reward.explosionRadius:F1}, 伤害 {reward.explosionDamage}");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 爆炸奖励执行异常: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// 给予能力奖励：给目标授予永久能力（不会重复授予）
        /// </summary>
        private static void ExecuteAbilityGiveReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.abilitiesToGive == null || reward.abilitiesToGive.Count == 0 || targets == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.abilities == null) continue;

                foreach (AbilityDef abilityDef in reward.abilitiesToGive)
                {
                    if (abilityDef == null) continue;
                    if (!target.abilities.abilities.Any(a => a.def == abilityDef))
                    {
                        target.abilities.GainAbility(abilityDef);
                        LogUtil.Message($"[QING_Traits] 授予能力: {target.LabelShort} → {abilityDef.label}");
                    }
                }
            }
        }

        /// <summary>
        /// 播放音效奖励：在指定目标位置播放一次性音效
        /// </summary>
        private static void ExecuteSoundPlayReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (reward.soundDef == null || traitHolder == null || !traitHolder.Spawned || traitHolder.MapHeld == null) return;

            try
            {
                // 参考HediffComp_伤害触发器 / 护盾系统：直接传 TargetInfo 即可
                reward.soundDef.PlayOneShot(new TargetInfo(traitHolder.Position, traitHolder.MapHeld, false));
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Traits] 音效播放异常: {ex.Message}");
            }
        }

        /// <summary>
        /// 视觉效果奖励：复用死亡效果管理器的DeathEffect_Visual全量逻辑
        /// 支持 Gas/Foam/Explosion/Smoke/Custom 五种类型
        /// 【注意】已放宽 Spawned 守卫：支持死亡场景（Spawned=false但PositionHeld仍有效）
        /// </summary>
        private static void ExecuteVisualEffectReward(TraitRewardConfig reward, Pawn traitHolder, Map map)
        {
            if (traitHolder == null || map == null) return;
            IntVec3 position = traitHolder.PositionHeld.IsValid ? traitHolder.PositionHeld : traitHolder.Position;
            if (!position.IsValid) return;
            if (reward.visualEffectRadius <= 0f) return;

            string effectType = (reward.visualEffectType ?? "Gas").ToLower();
            float intensity = Mathf.Max(0.1f, reward.visualEffectIntensity);

            try
            {
                switch (effectType)
                {
                    case "gas":
                        if (reward.visualEffectUseFilth)
                            VisualHelper_CreateFilth(position, map,
                                string.IsNullOrEmpty(reward.visualEffectFilthDefName) ? "Filth_Slime" : reward.visualEffectFilthDefName,
                                reward.visualEffectRadius, intensity);
                        else
                            VisualHelper_CreateEffecterRange(position, map,
                                string.IsNullOrEmpty(reward.visualEffectEffecterDefName) ? "ToxGasReleasing" : reward.visualEffectEffecterDefName,
                                reward.visualEffectRadius, reward.visualEffectDuration, intensity);
                        break;

                    case "foam":
                        VisualHelper_CreateFilth(position, map,
                            string.IsNullOrEmpty(reward.visualEffectFilthDefName) ? "Filth_Slime" : reward.visualEffectFilthDefName,
                            reward.visualEffectRadius, intensity);
                        break;

                    case "explosion":
                        VisualHelper_CreateEffecterSingle(position, map,
                            string.IsNullOrEmpty(reward.visualEffectEffecterDefName) ? "Explosion" : reward.visualEffectEffecterDefName,
                            reward.visualEffectDuration);
                        break;

                    case "smoke":
                        if (reward.visualEffectUseFilth)
                            VisualHelper_CreateFilth(position, map,
                                string.IsNullOrEmpty(reward.visualEffectFilthDefName) ? "Filth_Ash" : reward.visualEffectFilthDefName,
                                reward.visualEffectRadius, intensity);
                        else
                            VisualHelper_CreateEffecterRange(position, map,
                                string.IsNullOrEmpty(reward.visualEffectEffecterDefName) ? "Smoke" : reward.visualEffectEffecterDefName,
                                reward.visualEffectRadius, reward.visualEffectDuration, intensity);
                        break;

                    case "custom":
                        if (!string.IsNullOrEmpty(reward.visualEffectFilthDefName))
                            VisualHelper_CreateFilth(position, map, reward.visualEffectFilthDefName,
                                reward.visualEffectRadius, intensity);
                        else if (!string.IsNullOrEmpty(reward.visualEffectEffecterDefName))
                            VisualHelper_CreateEffecterRange(position, map, reward.visualEffectEffecterDefName,
                                reward.visualEffectRadius, reward.visualEffectDuration, intensity);
                        else
                            LogUtil.Warning("[QING_Traits] 视觉效果(Custom)：需要指定 effecterDef 或 filthDef");
                        break;

                    default:
                        LogUtil.Warning($"[QING_Traits] 视觉效果：未知类型 {effectType}");
                        break;
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 视觉效果奖励执行异常: {ex.Message}\n{ex.StackTrace}");
            }
        }

        // ----- 视觉效果辅助方法（复用自DeathEffect_Visual） -----
        private static void VisualHelper_CreateEffecterRange(IntVec3 position, Map map, string defName, float radius, float duration, float intensity)
        {
            EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamed(defName, false);
            if (effecterDef == null)
            {
                VisualHelper_CreateParticle(position, map, radius, intensity);
                LogUtil.Warning($"[QING_Traits] 未找到 EffecterDef: {defName}，退化为粒子效果");
                return;
            }

            int maxEffects = Mathf.Min(50, (int)(radius * radius * Mathf.PI * intensity));
            int count = 0;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(position, Mathf.CeilToInt(radius), true))
            {
                if (!cell.InBounds(map) || cell.DistanceTo(position) > radius) continue;
                Effecter effect = effecterDef.Spawn();
                effect.Trigger(new TargetInfo(cell, map), new TargetInfo(cell, map));
                map.effecterMaintainer.AddEffecterToMaintain(effect, cell, Mathf.Max(1, (int)(duration * 60f)));
                if (++count >= maxEffects) break;
            }
            LogUtil.Message($"[QING_Traits] 视觉Effecter范围：{defName} × {count}");
        }

        private static void VisualHelper_CreateEffecterSingle(IntVec3 position, Map map, string defName, float duration)
        {
            EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamed(defName, false);
            if (effecterDef == null)
            {
                VisualHelper_CreateParticle(position, map, 1f, 1f);
                return;
            }
            Effecter effect = effecterDef.Spawn();
            effect.Trigger(new TargetInfo(position, map), new TargetInfo(position, map));
            map.effecterMaintainer.AddEffecterToMaintain(effect, position, Mathf.Max(1, (int)(duration * 60f)));
        }

        private static void VisualHelper_CreateFilth(IntVec3 position, Map map, string defName, float radius, float intensity)
        {
            ThingDef filthDef = DefDatabase<ThingDef>.GetNamed(defName, false);
            if (filthDef == null)
            {
                VisualHelper_CreateParticle(position, map, radius, intensity);
                LogUtil.Warning($"[QING_Traits] 未找到 FilthDef: {defName}，退化为粒子效果");
                return;
            }

            int maxEffects = Mathf.Min(30, (int)(radius * radius * Mathf.PI * intensity * 0.5f));
            int count = 0;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(position, Mathf.CeilToInt(radius), true))
            {
                if (!cell.InBounds(map) || cell.DistanceTo(position) > radius) continue;
                FilthMaker.TryMakeFilth(cell, map, filthDef, (int)(1 + intensity));
                if (++count >= maxEffects) break;
            }
            LogUtil.Message($"[QING_Traits] 视觉Filth：{defName} × {count}");
        }

        private static void VisualHelper_CreateParticle(IntVec3 position, Map map, float radius, float intensity)
        {
            int count = Mathf.Min(20, (int)(radius * 5 * intensity));
            for (int i = 0; i < count; i++)
            {
                IntVec3 pos = position + GenRadial.RadialPattern[i % GenRadial.RadialPattern.Length];
                if (pos.InBounds(map)) FleckMaker.ThrowDustPuff(pos.ToVector3(), map, 1f + intensity * 0.5f);
            }
        }

        /// <summary>
        /// 范围内施加Hediff奖励：复用DeathEffect_Status逻辑，带阵营/有机筛选
        /// 【注意】已放宽 Spawned 守卫：支持死亡场景（Spawned=false但PositionHeld仍有效）
        /// </summary>
        private static void ExecuteHediffInRadiusReward(TraitRewardConfig reward, Pawn traitHolder, Map map)
        {
            if (traitHolder == null || map == null) return;
            IntVec3 position = traitHolder.PositionHeld.IsValid ? traitHolder.PositionHeld : traitHolder.Position;
            if (!position.IsValid) return;
            if (reward.hediffDef == null || reward.targetRadius <= 0f) return;
            int affected = 0;

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(position, Mathf.CeilToInt(reward.targetRadius), true))
            {
                if (!cell.InBounds(map) || cell.DistanceTo(position) > reward.targetRadius) continue;

                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is not Pawn p) continue;
                    if (p == null || p.Dead) continue;
                    if (!reward.affectIncludeSelf && p == traitHolder) continue;
                    if (reward.affectOrganicsOnly && p.RaceProps.IsMechanoid) continue;

                    bool shouldAffect = true;
                    bool isEnemy = p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer);
                    bool isAlly = p.Faction != null && !p.Faction.HostileTo(Faction.OfPlayer);

                    if (reward.affectEnemiesOnly && !isEnemy) shouldAffect = false;
                    else if (reward.affectAlliesOnly && !(isAlly || p.Faction == Faction.OfPlayer)) shouldAffect = false;
                    else if (p.Faction == null && (reward.affectEnemiesOnly || reward.affectAlliesOnly)) shouldAffect = false;

                    if (!shouldAffect) continue;

                    Hediff hediff = HediffMaker.MakeHediff(reward.hediffDef, p);
                    if (reward.hediffSeverity > 0f) hediff.Severity = reward.hediffSeverity;
                    if (reward.hediffDuration > 0 && hediff is HediffWithComps hc)
                    {
                        var comp = hc.TryGetComp<HediffComp_Disappears>();
                        if (comp != null) comp.ticksToDisappear = reward.hediffDuration;
                    }
                    p.health.AddHediff(hediff);
                    affected++;
                }
            }

            if (affected > 0)
                LogUtil.Message($"[QING_Traits] 范围内施加Hediff: {reward.hediffDef.label} → {affected} 个目标 (R={reward.targetRadius:F1})");
        }

        /// <summary>
        /// 范围内施加心情奖励：复用DeathEffect_Mood逻辑，带阵营筛选
        /// 【注意】已放宽 Spawned 守卫：支持死亡场景（Spawned=false但PositionHeld仍有效）
        /// </summary>
        private static void ExecuteMoodInRadiusReward(TraitRewardConfig reward, Pawn traitHolder, Map map)
        {
            if (traitHolder == null || map == null) return;
            IntVec3 position = traitHolder.PositionHeld.IsValid ? traitHolder.PositionHeld : traitHolder.Position;
            if (!position.IsValid) return;
            if (string.IsNullOrEmpty(reward.thoughtDef) || reward.targetRadius <= 0f) return;

            ThoughtDef thoughtDef = DefDatabase<ThoughtDef>.GetNamedSilentFail(reward.thoughtDef);
            if (thoughtDef == null)
            {
                LogUtil.Warning($"[QING_Traits] 范围内心情奖励：未找到 ThoughtDef: {reward.thoughtDef}");
                return;
            }

            int affected = 0;

            foreach (Pawn p in map.mapPawns.AllPawns)
            {
                if (p == null || p.Dead || p.needs?.mood == null) continue;
                if (!reward.affectIncludeSelf && p == traitHolder) continue;
                if (reward.affectOrganicsOnly && p.RaceProps.IsMechanoid) continue;
                if (position.DistanceTo(p.Position) > reward.targetRadius) continue;

                bool isEnemy = p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer);
                bool isAlly = p.Faction != null && !p.Faction.HostileTo(Faction.OfPlayer);
                bool shouldAffect = true;

                if (reward.affectEnemiesOnly && !isEnemy) shouldAffect = false;
                else if (reward.affectAlliesOnly && !(isAlly || p.Faction == Faction.OfPlayer)) shouldAffect = false;

                if (!shouldAffect) continue;

                Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(thoughtDef);
                thought.moodPowerFactor = reward.moodMultiplier;
                p.needs.mood.thoughts.memories.TryGainMemory(thought);
                affected++;
            }

            if (affected > 0)
                LogUtil.Message($"[QING_Traits] 范围内心情: {thoughtDef.label} → {affected} 个小人 (R={reward.targetRadius:F1})");
        }

        /// <summary>
        /// 治疗生命值奖励：固定值+百分比叠加，可选自动治疗伤口
        /// </summary>
        private static void ExecuteHealReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (targets == null || targets.Count == 0) return;
            if (reward.healAmount <= 0f && reward.healPercentOfMax <= 0f && !reward.healTendWounds) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.health == null) continue;

                try
                {
                    float healTotal = 0f;
                    // P0修复：RimWorld 1.6 正确属性名是 RaceProps.baseBodySize（小写开头）
                    if (reward.healAmount > 0f) healTotal += reward.healAmount;
                    if (reward.healPercentOfMax > 0f) healTotal += target.health.summaryHealth.SummaryHealthPercent * target.RaceProps.baseBodySize * 100f * reward.healPercentOfMax;

                    if (healTotal > 0f)
                    {
                        // P0修复：Pawn_HealthTracker 没有 Heal() 方法，需要遍历伤口逐个治疗
                        // 思路：把healTotal分配给所有 Hediff_Injury，逐个降低Severity
                        List<Hediff> hediffs = target.health.hediffSet.hediffs;
                        float remaining = healTotal;
                        for (int i = hediffs.Count - 1; i >= 0 && remaining > 0f; i--)
                        {
                            if (hediffs[i] is Hediff_Injury injury && injury.Severity > 0f)
                            {
                                float toHeal = Mathf.Min(injury.Severity, remaining);
                                injury.Severity -= toHeal;
                                remaining -= toHeal;
                                if (injury.Severity <= 0f)
                                {
                                    target.health.RemoveHediff(injury);
                                }
                            }
                        }
                    }

                    if (reward.healTendWounds)
                    {
                        // 遍历所有未治疗的伤口并Tend
                        List<Hediff> hediffs = target.health.hediffSet.hediffs;
                        for (int i = hediffs.Count - 1; i >= 0; i--)
                        {
                            Hediff h = hediffs[i];
                            if (h is Hediff_Injury injury && !injury.IsTended() && injury.Severity > 0f)
                            {
                                injury.Tended(1f, 1f);
                            }
                        }
                    }

                    if (healTotal > 0f)
                        MoteMaker.MakeAttachedOverlay(target, DefDatabase<ThingDef>.GetNamedSilentFail("Mote_ResurrectFlash"), Vector3.zero);
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 治疗奖励异常 ({target.LabelShort}): {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 血源质奖励：支持固定值（UI点数×0.01）和最大百分比，需检查Biotech和Hemogenic基因
        /// 全部使用反射访问，避免编译时强依赖 Biotech 内部类型 HemogenComp
        /// </summary>
        private static void ExecuteHemogenGainReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (!ModsConfig.BiotechActive)
            {
                LogUtil.Warning("[QING_Traits] 血源质奖励执行失败：Biotech DLC 未激活！");
                return;
            }
            if (targets == null || targets.Count == 0) return;
            if (reward.hemogenAmount <= 0f && reward.hemogenPercentOfMax <= 0f) return;

            // P0修复：不能直接写 HemogenComp 类型名（编译时会找不到）
            // 一次性通过反射解析 HemogenComp 类型、字段、属性
            Type hemogenCompType = null;
            System.Reflection.FieldInfo hemogenField = null;
            System.Reflection.PropertyInfo piValue = null;
            System.Reflection.PropertyInfo piMax = null;

            try
            {
                // 在所有已加载程序集中寻找 RimWorld.HemogenComp 类型
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    hemogenCompType = asm.GetType("RimWorld.HemogenComp", throwOnError: false);
                    if (hemogenCompType != null) break;
                }
                if (hemogenCompType == null)
                {
                    LogUtil.Warning("[QING_Traits] 血源质奖励：未找到 HemogenComp 类型");
                    return;
                }

                // 解析 Pawn_GeneTracker 中存储 HemogenComp 的字段（字段名不确定，按字段类型匹配）
                foreach (var f in typeof(Pawn_GeneTracker).GetFields(
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic))
                {
                    if (f.FieldType == hemogenCompType)
                    {
                        hemogenField = f;
                        break;
                    }
                }
                if (hemogenField == null)
                {
                    LogUtil.Warning("[QING_Traits] 血源质奖励：未找到 Pawn_GeneTracker 中的 HemogenComp 字段");
                    return;
                }

                // 解析 HemogenComp.Value 和 HemogenComp.Max 属性
                piValue = hemogenCompType.GetProperty("Value",
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic);
                piMax = hemogenCompType.GetProperty("Max",
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic);

                if (piValue == null || piMax == null)
                {
                    LogUtil.Warning("[QING_Traits] 血源质奖励：未找到 HemogenComp.Value/Max 属性");
                    return;
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 血源质奖励：反射初始化失败: {ex.Message}");
                return;
            }

            // 正式遍历小人执行奖励
            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.genes == null) continue;

                try
                {
                    // 检查是否具有Hemogenic基因（血源质上限的前提）
                    if (!target.genes.GenesListForReading.Any(g => g.def.defName.EqualsIgnoreCase("Hemogenic")))
                        continue;

                    object hemogenComp = hemogenField.GetValue(target.genes);
                    if (hemogenComp == null) continue;

                    float maxVal = (float)piMax.GetValue(hemogenComp);
                    float curVal = (float)piValue.GetValue(hemogenComp);

                    float gain = 0f;
                    // 固定值：UI显示点数 → 内部float（×0.01）
                    if (reward.hemogenAmount > 0f) gain += reward.hemogenAmount * 0.01f;
                    // 百分比：基于 HemogenComp.Max
                    if (reward.hemogenPercentOfMax > 0f) gain += maxVal * reward.hemogenPercentOfMax;
                    if (gain <= 0f) continue;

                    float newValue = Mathf.Min(maxVal, curVal + gain);
                    piValue.SetValue(hemogenComp, newValue);
                    float actualGain = newValue - curVal;

                    LogUtil.Message($"[QING_Traits] 血源质获得: {target.LabelShort} +{actualGain * 100f:F1}点 ({curVal * 100f:F1} → {newValue * 100f:F1})");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 血源质奖励异常 ({target?.LabelShort ?? "null"}): {ex.Message}");
                }
            }
        }

        // ==================== 事件计数器扩展奖励实现 ====================

        /// <summary>
        /// 特性奖励：给予目标特性（原 DamageCounterTraitReward）
        /// 若目标已有同 Def 特性则跳过（与原版 HasTrait 判定一致）
        /// </summary>
        private static void ExecuteTraitGiveReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.traitDef == null || targets == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.story?.traits == null) continue;
                if (target.story.traits.HasTrait(reward.traitDef)) continue;

                try
                {
                    Trait trait = new(reward.traitDef, reward.traitDegree);
                    target.story.traits.GainTrait(trait);
                    LogUtil.Message($"[QING_Traits] 特性获得: {target.LabelShort} - {reward.traitDef.label} (degree={reward.traitDegree})");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 特性给予异常 ({target?.LabelShort ?? "null"}): {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 移除特性奖励（原 DamageCounterRemoveTraitReward）
        /// 按 Def+Degree 精确匹配后移除
        /// </summary>
        private static void ExecuteTraitRemoveReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.traitDef == null || targets == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.story?.traits == null) continue;

                try
                {
                    var trait = target.story.traits.allTraits
                        .FirstOrDefault(t => t.def == reward.traitDef && t.Degree == reward.traitDegree);
                    if (trait != null)
                    {
                        target.story.traits.RemoveTrait(trait);
                        LogUtil.Message($"[QING_Traits] 特性移除: {target.LabelShort} - {reward.traitDef.label}");
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 特性移除异常 ({target?.LabelShort ?? "null"}): {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 基因奖励：给予指定基因（原 DamageCounterGeneReward，需 Biotech DLC）
        /// 目标已有该激活基因时跳过
        /// </summary>
        private static void ExecuteGeneGiveReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.geneDef == null || targets == null) return;

            if (!ModsConfig.BiotechActive)
            {
                LogUtil.Warning("[QING_Traits] 基因奖励执行失败：Biotech DLC 未激活！");
                return;
            }

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.genes == null) continue;
                if (target.genes.HasActiveGene(reward.geneDef)) continue;

                try
                {
                    target.genes.AddGene(reward.geneDef, false);
                    LogUtil.Message($"[QING_Traits] 基因获得: {target.LabelShort} - {reward.geneDef.label}");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 基因给予异常 ({target?.LabelShort ?? "null"}): {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 随机基因奖励（原 DamageCounterRandomGeneReward，需 Biotech DLC）
        /// geneRandomFromAll=true 从全库过滤（biostatCpx<10、剔除Archite），否则从 genePool 抽取
        /// 使用 MPSafeRandom 保证联机跨端一致
        /// </summary>
        private static void ExecuteGeneRandomReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (targets == null || targets.Count == 0) return;

            if (!ModsConfig.BiotechActive)
            {
                LogUtil.Warning("[QING_Traits] 随机基因奖励执行失败：Biotech DLC 未激活！");
                return;
            }

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.genes == null) continue;

                try
                {
                    var geneSet = target.genes;

                    List<GeneDef> availableGenes;
                    if (reward.geneRandomFromAll)
                    {
                        availableGenes = [.. DefDatabase<GeneDef>.AllDefs
                            .Where(g => !geneSet.HasActiveGene(g) &&
                                       g.displayCategory != null &&
                                       g.biostatCpx < 10 &&
                                       !g.defName.Contains("Archite") &&
                                       // 可选：排除外貌类基因（发色/肤色/发型/体型等）
                                       (!reward.geneExcludeAppearance || !IsAppearanceGene(g)))];
                    }
                    else
                    {
                        if (reward.genePool == null || reward.genePool.Count == 0) continue;
                        availableGenes = [.. reward.genePool.Where(g => !geneSet.HasActiveGene(g))];
                    }

                    if (availableGenes.Count == 0) continue;

                    int count = Mathf.Min(reward.geneRandomCount, availableGenes.Count);
                    for (int i = 0; i < count; i++)
                    {
                        int randomIndex = MPSafeRandom.Range(0, availableGenes.Count, target, "GeneReward");
                        GeneDef selectedGene = availableGenes[randomIndex];
                        availableGenes.RemoveAt(randomIndex);
                        geneSet.AddGene(selectedGene, false);
                        LogUtil.Message($"[QING_Traits] 随机基因获得: {target.LabelShort} - {selectedGene.label}");
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 随机基因奖励异常 ({target?.LabelShort ?? "null"}): {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 判断是否为外貌类基因
        /// 原版 Biotech 的发色/肤色/发型/体型等外观基因，其 displayCategory 分类名均以 "Cosmetic" 开头
        /// （如 Cosmetic_Skin=肤色、Cosmetic_Hair=发色、Cosmetic=发型/耳朵/鼻子等、Cosmetic_Body=体型）
        /// 该规律同样适用于遵循原版规范的其他 mod 基因
        /// </summary>
        private static bool IsAppearanceGene(GeneDef gene)
        {
            return gene?.displayCategory?.defName?.StartsWith("Cosmetic") == true;
        }

        /// <summary>
        /// 天气奖励（原 DamageCounterTriggerWeather）
        /// 切换当前地图天气，优先取传入 map，其次取 traitHolder.MapHeld
        /// 注：weatherDurationTicks 在 RimWorld 中由天气管理器内部决定，此处不额外强制时长
        /// </summary>
        private static void ExecuteWeatherReward(TraitRewardConfig reward, Pawn traitHolder, Map map)
        {
            if (reward.weatherDef == null) return;

            Map targetMap = map ?? traitHolder?.MapHeld;
            if (targetMap == null) return;

            try
            {
                targetMap.weatherManager.TransitionTo(reward.weatherDef);
                LogUtil.Message($"[QING_Traits] 天气切换: {targetMap} → {reward.weatherDef.label}");
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Traits] 天气切换异常: {ex.Message}");
            }
        }

        /// <summary>
        /// 武器品质升级奖励（原 DamageCounterWeaponUpgradeReward · 血淬锻造）
        /// 目标槽位武器品质提升 weaponQualityLevels 级，上限 weaponMaxQuality（默认Legendary）
        /// 消息规则：仅在配置了对应 message 字段时通过 Messages.Message 显示，未配置则静默执行
        /// 占位符：{PAWN}/{WEAPON}/{OLD_QUALITY}/{NEW_QUALITY}/{SLOT} 与 {0}/{1}
        /// </summary>
        private static void ExecuteWeaponUpgradeReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (traitHolder == null || traitHolder.equipment == null) return;

            try
            {
                ThingWithComps weapon = reward.weaponSlot switch
                {
                    WeaponUpgradeSlot.Primary => traitHolder.equipment.Primary,
                    // RimWorld 1.6 不支持副手装备槽位，预留
                    _ => null
                };

                string slotLabel = reward.weaponSlot == WeaponUpgradeSlot.Primary
                    ? "QING_WeaponUpgrade_SlotPrimary".Translate()
                    : "QING_WeaponUpgrade_SlotSecondary".Translate();

                // 无武器
                if (weapon == null)
                {
                    if (!reward.weaponNoWeaponMessage.NullOrEmpty())
                    {
                        string msg = FormatWeaponMessage(reward.weaponNoWeaponMessage,
                            new Dictionary<string, string>
                            {
                                { "PAWN", traitHolder.LabelShort },
                                { "SLOT", slotLabel }
                            });
                        Messages.Message(msg, traitHolder, MessageTypeDefOf.RejectInput);
                    }
                    return;
                }

                CompQuality qualityComp = weapon.TryGetComp<CompQuality>();
                if (qualityComp == null)
                {
                    if (!reward.weaponCannotImproveMessage.NullOrEmpty())
                    {
                        string msg = FormatWeaponMessage(reward.weaponCannotImproveMessage,
                            new Dictionary<string, string> { { "0", weapon.LabelCap } });
                        Messages.Message(msg, traitHolder, MessageTypeDefOf.RejectInput);
                    }
                    return;
                }

                QualityCategory maxQ = reward.weaponMaxQuality ?? QualityCategory.Legendary;

                // 已达上限
                if (qualityComp.Quality >= maxQ)
                {
                    if (!reward.weaponMaxQualityMessage.NullOrEmpty())
                    {
                        string msg = FormatWeaponMessage(reward.weaponMaxQualityMessage,
                            new Dictionary<string, string>
                            {
                                { "0", weapon.LabelCap },
                                { "1", qualityComp.Quality.GetLabel() }
                            });
                        Messages.Message(msg, traitHolder, MessageTypeDefOf.NeutralEvent);
                    }
                    return;
                }

                QualityCategory currentQuality = qualityComp.Quality;
                int targetQualityInt = (int)currentQuality + reward.weaponQualityLevels;
                int maxQualityInt = (int)maxQ;
                if (targetQualityInt > maxQualityInt) targetQualityInt = maxQualityInt;
                QualityCategory targetQuality = (QualityCategory)targetQualityInt;

                string oldQualityLabel = currentQuality.GetLabel();
                string newQualityLabel = targetQuality.GetLabel();

                qualityComp.SetQuality(targetQuality, ArtGenerationContext.Colony);

                // 成功消息
                if (!reward.weaponSuccessMessage.NullOrEmpty())
                {
                    string msg = FormatWeaponMessage(reward.weaponSuccessMessage,
                        new Dictionary<string, string>
                        {
                            { "PAWN", traitHolder.LabelShort },
                            { "WEAPON", weapon.LabelCap },
                            { "OLD_QUALITY", oldQualityLabel },
                            { "NEW_QUALITY", newQualityLabel },
                            { "SLOT", slotLabel }
                        });
                    Messages.Message(msg, traitHolder, MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    LogUtil.Message($"[QING_Traits] 武器升级: {traitHolder.LabelShort} - {weapon.LabelCap} {oldQualityLabel} → {newQualityLabel}");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Traits] 武器升级奖励异常: {ex.Message}");
            }
        }

        /// <summary>
        /// 消息占位符替换辅助（{KEY} → value）
        /// </summary>
        private static string FormatWeaponMessage(string template, Dictionary<string, string> parameters)
        {
            if (template.NullOrEmpty()) return null;
            string result = template;
            if (parameters != null)
            {
                foreach (var kv in parameters)
                {
                    result = result.Replace("{" + kv.Key + "}", kv.Value);
                }
            }
            return result;
        }

        /// <summary>
        /// 阶段切换奖励（原 DamageCounterNextStage）
        /// 为 traitHolder 添加下一阶段 Hediff；若已存在该下一阶段 Hediff 则跳过（防重复）
        /// 【注意】原事件计数器 Comp 从未消费 nextStages 字段，此实现为补全原设计意图
        /// </summary>
        private static void ExecuteNextStageReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (reward.nextStageHediffDef == null || traitHolder == null) return;
            if (traitHolder.health?.hediffSet == null) return;

            try
            {
                // 防重复：已有下一阶段 Hediff 则不再添加
                if (traitHolder.health.hediffSet.GetFirstHediffOfDef(reward.nextStageHediffDef) != null) return;

                Hediff newHediff = HediffMaker.MakeHediff(reward.nextStageHediffDef, traitHolder);
                traitHolder.health.AddHediff(newHediff);
                LogUtil.Message($"[QING_Traits] 阶段切换: {traitHolder.LabelShort} → {reward.nextStageHediffDef.label}");
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Traits] 阶段切换异常: {ex.Message}");
            }
        }

        #endregion

        #region ==================== 护盾破裂专属效果实现 ====================

        /// <summary>
        /// 灭火泡沫爆炸：扑灭范围内火焰，并在地面留下灭火泡沫污渍
        /// 参考：Vanya_ShieldBelt 的 fireFoamBurster 实现
        /// </summary>
        /// <param name="pawn">触发爆炸的Pawn（通常是护盾持有者）</param>
        /// <param name="radius">爆炸半径（格）</param>
        private static void ExecuteExtinguishExplosion(Pawn pawn, float radius)
        {
            if (pawn == null || !pawn.Spawned || pawn.MapHeld == null)
            {
                LogUtil.Warning("[QING_Traits] 灭火泡沫爆炸执行失败：Pawn 未生成或地图为空");
                return;
            }

            try
            {
                GenExplosion.DoExplosion(
                    center: pawn.PositionHeld,
                    map: pawn.MapHeld,
                    radius: radius,
                    damType: DamageDefOf.Extinguish,
                    instigator: pawn,
                    damAmount: 9999,                    // 高伤害确保扑灭所有火焰
                    armorPenetration: -1f,
                    explosionSound: DamageDefOf.Extinguish.soundExplosion,
                    postExplosionSpawnThingDef: ThingDefOf.Filth_FireFoam,
                    postExplosionSpawnChance: 1f,
                    postExplosionSpawnThingCount: 2);

                LogUtil.Message($"[QING_Traits] 灭火泡沫爆炸：位置 {pawn.PositionHeld}, 半径 {radius:F1}");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 灭火泡沫爆炸执行异常: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// 致盲烟雾爆炸：释放 BlindSmoke 气体，遮蔽视野干扰敌人瞄准
        /// 参考：Vanya_ShieldBelt 的 breakWithSmoke 实现
        /// </summary>
        /// <param name="pawn">触发爆炸的Pawn</param>
        /// <param name="radius">爆炸半径（格）</param>
        private static void ExecuteSmokeExplosion(Pawn pawn, float radius)
        {
            if (pawn == null || !pawn.Spawned || pawn.MapHeld == null)
            {
                LogUtil.Warning("[QING_Traits] 烟雾爆炸执行失败：Pawn 未生成或地图为空");
                return;
            }

            try
            {
                GenExplosion.DoExplosion(
                    center: pawn.PositionHeld,
                    map: pawn.MapHeld,
                    radius: radius,
                    damType: DamageDefOf.Smoke,
                    instigator: pawn,
                    damAmount: -1,                       // -1 表示使用 DamageDef 默认值
                    armorPenetration: -1f,
                    postExplosionGasType: GasType.BlindSmoke,
                    postExplosionGasAmount: 255,
                    screenShakeFactor: 0f);              // 烟雾不震屏

                LogUtil.Message($"[QING_Traits] 致盲烟雾爆炸：位置 {pawn.PositionHeld}, 半径 {radius:F1}");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 烟雾爆炸执行异常: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// EMP爆炸：对范围内机械族与能量护盾造成伤害与瘫痪
        /// </summary>
        /// <param name="pawn">触发爆炸的Pawn</param>
        /// <param name="radius">爆炸半径（格）</param>
        private static void ExecuteEmpExplosion(Pawn pawn, float radius)
        {
            if (pawn == null || !pawn.Spawned || pawn.MapHeld == null)
            {
                LogUtil.Warning("[QING_Traits] EMP爆炸执行失败：Pawn 未生成或地图为空");
                return;
            }

            try
            {
                GenExplosion.DoExplosion(
                    center: pawn.PositionHeld,
                    map: pawn.MapHeld,
                    radius: radius,
                    damType: DamageDefOf.EMP,
                    instigator: pawn,
                    damAmount: 30,
                    armorPenetration: -1f);

                LogUtil.Message($"[QING_Traits] EMP爆炸：位置 {pawn.PositionHeld}, 半径 {radius:F1}");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] EMP爆炸执行异常: {ex.Message}\n{ex.StackTrace}");
            }
        }

        #endregion

        #region ==================== 目标解析 ====================

        public static List<Pawn> ResolveTargets(
            TraitRewardTarget targetType,
            Pawn traitHolder,
            Pawn organizer,
            Map map,
            float searchRadius = 5f,
            bool affectEnemiesOnly = false,
            bool affectAlliesOnly = false,
            bool affectOrganicsOnly = false,
            bool affectIncludeSelf = false)
        {
            var result = new List<Pawn>();

            switch (targetType)
            {
                case TraitRewardTarget.None:
                    break;

                case TraitRewardTarget.Self:
                    if (traitHolder != null)
                        result.Add(traitHolder);
                    break;

                case TraitRewardTarget.Organizer:
                    if (organizer != null)
                        result.Add(organizer);
                    break;

                case TraitRewardTarget.AllParticipants:
                    if (traitHolder != null)
                        result.Add(traitHolder);
                    if (organizer != null && organizer != traitHolder)
                        result.Add(organizer);
                    break;

                case TraitRewardTarget.AllColonists:
                    if (map != null && map.mapPawns?.FreeColonists != null)
                        result.AddRange(map.mapPawns.FreeColonists.Where(p => p != null && !p.Dead));
                    break;

                case TraitRewardTarget.Slaves:
                    if (map != null && map.mapPawns?.AllPawnsSpawned != null)
                        result.AddRange(map.mapPawns.AllPawnsSpawned.Where(p => p != null && !p.Dead && p.IsSlaveOfColony));
                    break;

                case TraitRewardTarget.Prisoners:
                    if (map != null && map.mapPawns?.PrisonersOfColony != null)
                        result.AddRange(map.mapPawns.PrisonersOfColony.Where(p => p != null && !p.Dead));
                    break;

                // ===== 健康状态组件扩展目标类型 =====
                case TraitRewardTarget.NearbyEnemies:
                    ResolveNearbyPawns(result, traitHolder, map, searchRadius,
                        requireEnemy: true, requireAlly: false,
                        affectOrganicsOnly, affectIncludeSelf);
                    break;

                case TraitRewardTarget.NearbyAllies:
                    ResolveNearbyPawns(result, traitHolder, map, searchRadius,
                        requireEnemy: false, requireAlly: true,
                        affectOrganicsOnly, affectIncludeSelf);
                    break;

                case TraitRewardTarget.NearbyPawns:
                    ResolveNearbyPawns(result, traitHolder, map, searchRadius,
                        requireEnemy: affectEnemiesOnly, requireAlly: affectAlliesOnly,
                        affectOrganicsOnly, affectIncludeSelf);
                    break;

                case TraitRewardTarget.Attacker:
                case TraitRewardTarget.LastAttacker:
                    // 注：Attacker/LastAttacker 需调用方通过上下文注入，
                    // 此处返回空列表，实际使用时请调用 ResolveTargetsWithAttacker 重载
                    break;
            }

            return result;
        }

        /// <summary>
        /// 辅助方法：搜索范围内的小人并应用阵营/类型筛选
        /// </summary>
        private static void ResolveNearbyPawns(
            List<Pawn> result,
            Pawn centerPawn,
            Map map,
            float radius,
            bool requireEnemy,
            bool requireAlly,
            bool organicsOnly,
            bool includeSelf)
        {
            if (centerPawn == null || map == null || !centerPawn.Spawned || radius <= 0f)
                return;

            IntVec3 center = centerPawn.Position;
            Faction playerFaction = Faction.OfPlayer;

            int radiusInt = Mathf.CeilToInt(radius);
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radiusInt, true))
            {
                if (!cell.InBounds(map)) continue;
                if (cell.DistanceTo(center) > radius) continue;

                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is not Pawn p) continue;
                    if (p == null || p.Dead) continue;
                    if (!includeSelf && p == centerPawn) continue;
                    if (organicsOnly && p.RaceProps.IsMechanoid) continue;

                    bool isHostileToPlayer = p.Faction != null && p.Faction.HostileTo(playerFaction);
                    bool isAllyToPlayer = p.Faction != null && !p.Faction.HostileTo(playerFaction) && p.Faction != playerFaction;
                    bool isPlayer = p.Faction == playerFaction;

                    if (requireEnemy && !isHostileToPlayer) continue;
                    if (requireAlly && !isAllyToPlayer && !isPlayer) continue;

                    if (!result.Contains(p))
                        result.Add(p);
                }
            }
        }

        #endregion

        #region ==================== 工具方法 ====================

        public static void SendNotification(
            string messageText,
            string messageType,
            Pawn pawn,
            string letterTitleKey = null,
            string letterTextKey = null,
            string context = null)
        {
            if (pawn == null) return;

            if (!string.IsNullOrEmpty(messageText))
            {
                try
                {
                    string text = messageText.Replace("{PAWN_nameDef}", pawn.Name.ToStringShort)
                        .Replace("[PAWN_nameDef]", pawn.Name.ToStringShort)
                        .Replace("{PAWN_pronoun}", pawn.gender.GetPronoun())
                        .Replace("{PAWN_label}", pawn.LabelShort);

                    MessageTypeDef msgType = ResolveMessageType(messageType);

                    Messages.Message(text, new LookTargets(pawn), msgType);
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 消息通知异常: {ex.Message}");
                }
                return;
            }

            if (!string.IsNullOrEmpty(letterTitleKey) && !string.IsNullOrEmpty(letterTextKey))
            {
                try
                {
                    string title = letterTitleKey.Translate(pawn.Named("PAWN"));
                    string text = letterTextKey.Translate(
                        pawn.Named("PAWN"),
                        (context ?? "unknown").Named("CONTEXT"));

                    Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent, new LookTargets(pawn));
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 信件通知异常: {ex.Message}");
                }
            }
        }

        public static MessageTypeDef ResolveMessageType(string typeString)
        {
            if (string.IsNullOrEmpty(typeString))
                return MessageTypeDefOf.NeutralEvent;

            return typeString.ToLower() switch
            {
                "positive" => MessageTypeDefOf.PositiveEvent,
                "negative" => MessageTypeDefOf.NegativeEvent,
                "warning" => MessageTypeDefOf.NegativeEvent,
                "critical" => MessageTypeDefOf.NegativeEvent,
                "neutral" or _ => MessageTypeDefOf.NeutralEvent
            };
        }

        #endregion

        #region ==================== 仪式效果执行器（原 QING_RitualEffectExecutor） ====================

        public static void OnRitualFinished(LordJob_Ritual ritual)
        {
            if (ritual == null)
            {
                LogUtil.Warning("[QING_Traits] 仪式效果执行器收到 null ritual");
                return;
            }

            if (!ModsConfig.IdeologyActive)
                return;

            Map map = ritual.Map;
            if (map == null) return;

            // 【仅成功完成判定】原版在 ApplyOutcome() 中设置 cancelled 字段：
            //   正常完成 → cancelled=false；玩家取消/仪式失败 → cancelled=true。
            // 此处读取该字段，被取消或失败中止的仪式一律不发放奖励，
            // 与原版 RitualOutcomeEffectWorker_RemoveConsumableBuilding 的判定逻辑保持一致。
            if (ritual.cancelled)
            {
                LogUtil.Message($"[QING_Traits] 仪式被取消或失败，跳过效果触发: {GetRitualDefName(ritual)}");
                return;
            }

            Pawn organizer = ritual.Organizer;

            var allPawnsToCheck = new HashSet<Pawn>();

            if (organizer != null && !organizer.Dead)
                allPawnsToCheck.Add(organizer);

            try
            {
                var participants = ritual.assignments?.Participants;
                if (participants != null)
                {
                    foreach (var p in participants)
                    {
                        if (p != null && !p.Dead)
                            allPawnsToCheck.Add(p);
                    }
                }
            }
            catch { }

            if (allPawnsToCheck.Count == 0)
                return;

            string ritualDefName = GetRitualDefName(ritual);

            foreach (var pawn in allPawnsToCheck)
            {
                TryExecuteRitualEffectsForPawn(pawn, organizer, ritualDefName, map);
            }
        }

        private static void TryExecuteRitualEffectsForPawn(Pawn pawn, Pawn organizer, string ritualDefName, Map map)
        {
            if (pawn == null || pawn.Dead || pawn.story?.traits == null)
                return;

            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait?.def == null) continue;

                var extension = trait.def.GetModExtension<TraitRitualEffectExtension>();
                if (extension == null || !extension.enableRitualEffects) continue;

                foreach (var config in extension.ritualEffects)
                {
                    if (!config.IsValid) continue;
                    if (!config.MatchesRitual(ritualDefName)) continue;

                    ExecuteRewardList(config.rewards, pawn, organizer, map);
                    SendNotification(config.messageText, config.messageType, pawn, config.letterTitleKey, config.letterTextKey, ritualDefName);
                }
            }
        }

        private static string GetRitualDefName(LordJob_Ritual ritual)
        {
            try
            {
                var ritualBehavior = ritual?.Ritual;
                if (ritualBehavior != null)
                {
                    var defNameProp = ritualBehavior.GetType().GetProperty("defName",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy);
                    if (defNameProp != null)
                    {
                        var name = defNameProp.GetValue(ritualBehavior);
                        if (name is string s && !string.IsNullOrEmpty(s))
                            return s;
                    }
                    return ritualBehavior.ToString();
                }
            }
            catch { }

            return "Unknown";
        }

        #endregion

        #region ==================== 职位晋升效果执行器（原 QING_TitleEffectExecutor） ====================

        public static void OnTitleChanged(Pawn pawn, Faction faction, RoyalTitleDef prevTitle, RoyalTitleDef newTitle)
        {
            if (pawn == null)
            {
                LogUtil.Warning("[QING_Traits] 职位效果执行器收到 null pawn");
                return;
            }

            // 保留参数以匹配 Harmony 补丁原版签名，未来扩展阵营相关效果时使用
            _ = faction;

            if (!ModsConfig.RoyaltyActive)
                return;

            TitleChangeType changeType = DetermineTitleChangeType(prevTitle, newTitle);
            if (changeType == TitleChangeType.Promotion)
                LogUtil.Message($"[QING_Traits] 职位晋升检测: {pawn.LabelShort} - {prevTitle?.label ?? "无"} → {newTitle?.label ?? "无"}");

            TryExecuteTitleEffectsForPawn(pawn, changeType, newTitle);
        }

        private static TitleChangeType DetermineTitleChangeType(RoyalTitleDef prevTitle, RoyalTitleDef newTitle)
        {
            int prevSeniority = prevTitle?.seniority ?? -1;
            int newSeniority = newTitle?.seniority ?? -1;

            if (newSeniority > prevSeniority)
                return TitleChangeType.Promotion;

            if (newSeniority < prevSeniority)
                return TitleChangeType.Demotion;

            return TitleChangeType.Promotion;
        }

        private static void TryExecuteTitleEffectsForPawn(Pawn pawn, TitleChangeType changeType, RoyalTitleDef newTitle)
        {
            if (pawn == null || pawn.Dead || pawn.story?.traits == null)
                return;

            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait?.def == null) continue;

                var extension = trait.def.GetModExtension<TraitTitleEffectExtension>();
                if (extension == null || !extension.enableTitleEffects) continue;

                foreach (var config in extension.titleEffects)
                {
                    if (!config.IsValid) continue;
                    if (config.triggerOn != changeType) continue;

                    ExecuteRewardList(config.rewards, pawn, pawn, pawn.Map);

                    string messageText = !string.IsNullOrEmpty(config.messageText)
                        ? config.messageText
                            .Replace("{TITLE_label}", newTitle?.GetLabelFor(pawn.gender) ?? "")
                            .Replace("[TITLE_label]", newTitle?.GetLabelFor(pawn.gender) ?? "")
                        : null;

                    SendNotification(messageText, config.messageType, pawn, config.letterTitleKey, config.letterTextKey, newTitle?.label ?? "");
                }
            }
        }

        #endregion
    }
}