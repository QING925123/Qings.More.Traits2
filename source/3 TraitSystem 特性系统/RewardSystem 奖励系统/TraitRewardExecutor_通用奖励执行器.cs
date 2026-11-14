using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI.Group;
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
            ExecuteRewardList(rewards, selfPawn, selfPawn, map, damageAmount, null);
        }

        /// <summary>
        /// 简化版奖励执行入口（带攻击者上下文）：健康状态组件专用
        /// 在 ExecuteRewardListSimple 基础上注入 attacker，供 rewards 中 target=Attacker/LastAttacker 使用
        /// </summary>
        /// <param name="rewards">奖励配置列表</param>
        /// <param name="selfPawn">自身Pawn（作为traitHolder和organizer）</param>
        /// <param name="attacker">伤害来源Pawn（可为null，null时 Attacker 目标解析为空）</param>
        /// <param name="damageAmount">可选：上下文实际伤害量（伤害触发器传入，用于hediffDurationPerDamage计算；其余场景传0或省略即可）</param>
        public static void ExecuteRewardListSimpleWithAttacker(List<TraitRewardConfig> rewards, Pawn selfPawn, Pawn attacker, float damageAmount = 0f)
        {
            if (rewards == null || selfPawn == null) return;
            Map map = selfPawn.Spawned ? selfPawn.MapHeld : null;
            ExecuteRewardList(rewards, selfPawn, selfPawn, map, damageAmount, null, attacker);
        }

        /// <summary>
        /// 通用奖励执行入口：按顺序执行奖励列表中的所有奖励
        /// </summary>
        /// <param name="rewards">奖励配置列表</param>
        /// <param name="traitHolder">特性持有pawn</param>
        /// <param name="organizer">组织/发起者pawn</param>
        /// <param name="map">地图实例</param>
        /// <param name="damageAmount">可选：上下文实际伤害量（伤害触发器专属；其余场景传0即可）</param>
        /// <param name="spawnedItemsOut">可选：输出本次实际落地的物品，供通知消息定位到物品位置</param>
        public static void ExecuteRewardList(List<TraitRewardConfig> rewards, Pawn traitHolder, Pawn organizer, Map map, float damageAmount = 0f, IEnumerable<Pawn> ritualParticipants = null, Pawn attacker = null, List<Thing> spawnedItemsOut = null)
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
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteHediffReward(reward, targets, traitHolder, damageAmount);
                            break;

                        case TraitRewardType.Mood:
                            if (reward.target == TraitRewardTarget.None) break;
                            var moodTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteMoodReward(reward, moodTargets);
                            break;

                        case TraitRewardType.SpawnItem:
                            // 收集实际落地的物品，交给调用方用于把通知定位到物品位置
                            var spawnedItems = ExecuteSpawnItemReward(reward, traitHolder, organizer, map);
                            if (spawnedItems != null && spawnedItemsOut != null)
                                spawnedItemsOut.AddRange(spawnedItems);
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
                                    reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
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

                        case TraitRewardType.HediffRemove:
                            if (reward.target == TraitRewardTarget.None) break;
                            var removeTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteHediffRemoveReward(reward, removeTargets);
                            break;

                        case TraitRewardType.Explosion:
                            ExecuteExplosionReward(reward, traitHolder, map);
                            break;

                        case TraitRewardType.AbilityGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var abilityTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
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
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteHealReward(reward, healTargets);
                            break;

                        case TraitRewardType.HemogenGain:
                            if (reward.target == TraitRewardTarget.None) break;
                            var hemoTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteHemogenGainReward(reward, hemoTargets);
                            break;

                        case TraitRewardType.TraitGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var traitTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteTraitGiveReward(reward, traitTargets);
                            break;

                        case TraitRewardType.TraitRemove:
                            if (reward.target == TraitRewardTarget.None) break;
                            var traitRemoveTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteTraitRemoveReward(reward, traitRemoveTargets);
                            break;

                        // 随机特性：直接以 traitHolder 为唯一目标，不走 ResolveTargets。
                        // 原因：本奖励的主战场是「死亡时触发」（死亡效果管理器），此刻 pawn 已 Dead，
                        // 而目标解析层与 TraitGive 的执行守卫都会跳过 Dead 的 Pawn，
                        // 一旦走解析就会被整条吞掉。CorpseRise / Divide 同样直接吃 traitHolder，
                        // 这里与它们的处理保持一致。
                        case TraitRewardType.TraitRandom:
                            ExecuteTraitRandomReward(reward, traitHolder);
                            break;

                        case TraitRewardType.GeneGive:
                            if (reward.target == TraitRewardTarget.None) break;
                            var geneTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteGeneGiveReward(reward, geneTargets);
                            break;

                        case TraitRewardType.GeneRandom:
                            if (reward.target == TraitRewardTarget.None) break;
                            var geneRandomTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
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

                        case TraitRewardType.Inspiration:
                            if (reward.target == TraitRewardTarget.None) break;
                            var inspTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteInspirationReward(reward, inspTargets);
                            break;

                        case TraitRewardType.Honor:
                            if (reward.target == TraitRewardTarget.None) break;
                            var honorTargets = ResolveTargets(reward.target, traitHolder, organizer, map,
                                reward.targetRadius, reward.affectEnemiesOnly, reward.affectAlliesOnly,
                                reward.affectOrganicsOnly, reward.affectIncludeSelf, ritualParticipants, attacker);
                            ExecuteHonorReward(reward, honorTargets);
                            break;

                        // ===== 尸体/死亡类奖励（死亡效果管理器专用场景，其余组件调用时同样安全）=====
                        // 这两者都以「尸体」为唯一资源，谁先消耗谁生效，后来者静默跳过：
                        //   CorpseRise 经 ResurrectionUtility.TryResurrect 消耗尸体（corpse.InnerPawn=null + Destroy）
                        //   Divide     末尾 corpse.Destroy()
                        // 因此同一奖励列表里两者共存不会冲突，但推荐把 CorpseRise 写在 Divide 之前。
                        case TraitRewardType.CorpseRise:
                            ExecuteCorpseRiseReward(reward, traitHolder);
                            break;

                        case TraitRewardType.Divide:
                            ExecuteDivideReward(reward, traitHolder);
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

            // ===== 固定身体部位解析（配置了 hediffTargetBodyPart 且非随机模式时生效；null=全身） =====
            BodyPartRecord fixedBodyPart = null;
            if (!reward.hediffRandomBodyPart && reward.hediffTargetBodyPart != null && targets.Count > 0)
            {
                // 用第一个活着的目标解析 BodyPartRecord（身体结构同种族内一致）
                foreach (var firstAlive in targets)
                {
                    if (firstAlive == null || firstAlive.Dead || firstAlive.RaceProps?.body == null) continue;
                    fixedBodyPart = firstAlive.RaceProps.body.AllParts.FirstOrDefault(p => p.def == reward.hediffTargetBodyPart);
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

                // ===== 部位解析：随机模式按目标各自随机一个部位，否则沿用固定部位 =====
                BodyPartRecord targetBodyPart = reward.hediffRandomBodyPart
                    ? PickRandomBodyPart(target, reward.hediffRandomBodyPartOuterOnly)
                    : fixedBodyPart;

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

        /// <summary>
        /// 为指定目标随机抽取一个身体部位（蓄水池抽样，零 List 分配）。
        /// outerOnly=true 时只从外部部位中抽取（排除内脏/大脑等）；始终排除已缺失的部位。
        /// 无可用部位时返回 null（退化为全身）。
        /// </summary>
        private static BodyPartRecord PickRandomBodyPart(Pawn pawn, bool outerOnly)
        {
            if (pawn?.RaceProps?.body == null || pawn.health?.hediffSet == null) return null;

            BodyPartRecord picked = null;
            int seen = 0;
            foreach (BodyPartRecord part in pawn.RaceProps.body.AllParts)
            {
                // 只取外部部位（排除内脏/大脑等）
                if (outerOnly && part.depth != BodyPartDepth.Outside) continue;
                // 排除已缺失的部位
                if (pawn.health.hediffSet.PartIsMissing(part)) continue;

                seen++;
                // 蓄水池抽样：以 1/seen 的概率替换已选中的部位
                // 联机兼容：改用确定性随机数；index 传入本轮 seen，保证每次迭代取到不同随机值
                if (MPSafeRandom.Range(0, seen, pawn, "RewardPickBodyPart", seen) == 0) picked = part;
            }
            return picked;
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

        /// <summary>
        /// 执行「生成物品」奖励
        ///
        /// 返回本次实际落地的物品列表（可能因生成失败为空列表，异常入参返回 null），
        /// 供调用方在通知消息中把 LookTargets 指向物品本身，方便玩家定位。
        /// </summary>
        private static List<Thing> ExecuteSpawnItemReward(TraitRewardConfig reward, Pawn traitHolder, Pawn organizer, Map map)
        {
            if (reward.thingDef == null || map == null) return null;

            // 记录所有实际落地的物品，供通知消息定位使用
            var spawnedThings = new List<Thing>();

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
                if (GenDrop.TryDropSpawn(
                    thing,
                    spawnCell,
                    map,
                    ThingPlaceMode.Near,
                    out Thing placedThing)
                    && placedThing != null)
                {
                    spawnedThings.Add(placedThing);
                }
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
                    if (GenDrop.TryDropSpawn(
                        thing,
                        spawnCell,
                        map,
                        ThingPlaceMode.Near,
                        out Thing placedThing)
                        && placedThing != null)
                    {
                        spawnedThings.Add(placedThing);
                    }
                }
            }

            return spawnedThings;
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
                // 优先使用显式配置的类别；未配置则使用事件自身类别（而非固定 ThreatSmall）
                // 说明：非威胁类事件（如 VisitorGroup 的 FactionArrival）其类别 needsParmsPoints=false，
                //       DefaultParmsNow 不会填充点数（保持 -1），事件便会走原版自带逻辑（点数<0 时使用自带点数曲线），
                //       避免误用随财富膨胀的 DefaultThreatPointsNow 导致后期访客上百。
                IncidentCategoryDef categoryDef = null;
                if (!string.IsNullOrEmpty(reward.incidentCategory))
                {
                    categoryDef = DefDatabase<IncidentCategoryDef>.GetNamedSilentFail(reward.incidentCategory);
                }
                // 事件自身类别可能为 null，兜底 ThreatSmall 防止 DefaultParmsNow 空引用
                categoryDef ??= incident.category ?? IncidentCategoryDefOf.ThreatSmall;

                incidentParms = StorytellerUtility.DefaultParmsNow(categoryDef, map);
            }

            // 周期性效果组件：显式配置点数时覆盖 parms.points（-1=不覆盖，沿用 storyteller 默认）
            if (reward.incidentPoints > 0f)
            {
                incidentParms.points = reward.incidentPoints;
            }

            // 点数上限：防止后期殖民地财富膨胀导致事件规模失控（如访客上百人），-1=不限制
            if (reward.incidentPointsMax > 0f && incidentParms.points > reward.incidentPointsMax)
            {
                incidentParms.points = reward.incidentPointsMax;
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
                            // 联机兼容：替换 RandomElement，确保两端转换到同一个文化
                            var newIdeo = MPSafeRandom.SelectFromList(candidateIdeos, traitHolder, "ConvertToRitualIdeo");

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
                        // 联机兼容：替换 RandomElement，确保两端给出同一个灵感
                        var randomInspiration = MPSafeRandom.SelectFromList(
                            DefDatabase<InspirationDef>.AllDefsListForReading, traitHolder, "GiveRandomInspiration");
                        if (randomInspiration != null && !traitHolder.mindState.inspirationHandler.Inspired)
                        {
                            traitHolder.mindState.inspirationHandler.TryStartInspiration(randomInspiration, null, true);
                        }
                    }
                    break;

                // ==================== 通用自定义效果（原护盾破裂专属，任意组件可通过 Custom 奖励使用） ====================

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

                case "QING_GenerateRandomQuest":
                    // 清剿令(密文猎手)：生成一个自然随机任务
                    ExecuteGenerateRandomQuestReward(reward, traitHolder);
                    break;
            }
        }

        /// <summary>
        /// 生成自然随机任务奖励（清剿令/密文猎手专用 Custom 效果）
        /// 复用原版自然随机任务选择器：从全库（原版+DLC+本Mod投放）按权重抽取一个可运行任务，
        /// 生成后任务系统会自动弹出"任务到达"信件（QuestUtility 内部处理，无需额外 UI 文本）。
        /// </summary>
        private static void ExecuteGenerateRandomQuestReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            // 防御性空值检查：持有者必须存在且位于某个地图上
            if (traitHolder == null || traitHolder.MapHeld == null) return;

            Map map = traitHolder.MapHeld;

            // 任务点数：默认取当前叙事者威胁点数，与自然随机任务难度曲线一致
            float points = reward.questPoints > 0f
                ? reward.questPoints
                : StorytellerUtility.DefaultThreatPointsNow(map);

            // 从自然随机任务池中按权重选择一个当前可运行的任务（含本Mod投放任务；关闭开关的任务权重为0不会被选中）
            // 注意：原版选择器会无条件遍历 Find.QuestManager 里所有任务的人口判定
            //（StorytellerUtilityPopulation.get_AdjustedPopulationIncludingQuests），
            // 存档中只要有一个任务的小人列表含空引用（原版或其它 Mod 遗留），这里就会抛 NullReferenceException。
            // 这不是本 Mod 数据的问题，因此不记红色错误，改为告警 + 降级到自建任务池。
            QuestScriptDef chosen = null;
            try
            {
                chosen = NaturalRandomQuestChooser.ChooseNaturalRandomQuest(points, map);
            }
            catch (Exception ex)
            {
                LogUtil.Warning(
                    $"[QING_Traits] 清剿令译解：原版自然随机任务选择器抛出 {ex.GetType().Name}（{ex.Message}），" +
                    "已改走降级任务池。该异常通常来自存档中既有任务的空引用数据，与本 Mod 无关。");
                chosen = PickFallbackQuest(points, map, traitHolder);
            }

            if (chosen == null)
            {
                LogUtil.Warning("[QING_Traits] 清剿令译解：当前没有可生成的自然随机任务，本次触发落空。");
                return;
            }

            // 生成任务并加入任务管理器（生成阶段同样兜底，避免单个任务定义数据异常把奖励流程整条打断）
            Quest quest = null;
            try
            {
                quest = QuestUtility.GenerateQuestAndMakeAvailable(chosen, points);
            }
            catch (Exception ex)
            {
                LogUtil.Warning(
                    $"[QING_Traits] 清剿令译解：任务 {chosen.defName} 生成失败（{ex.GetType().Name}: {ex.Message}），本次触发落空。");
                return;
            }

            if (quest == null) return;

            // 非隐藏任务且定义允许时，发送"任务到达"信件（原版机制，自动本地化）
            if (!quest.hidden && chosen.sendAvailableLetter)
            {
                QuestUtility.SendLetterQuestAvailable(quest);
            }

            LogUtil.Message($"[QING_Traits] 清剿令译解成功：为殖民地生成了随机任务 {chosen.defName} (points={points:F0})");
        }

        /// <summary>
        /// 降级任务池：原版选择器不可用（抛异常）时的备用抽取。
        ///
        /// 与原版 NaturalRandomQuestChooser 的差异（故意为之）：
        ///   - 不按 generationChance 权重，只按候选集合等概率抽取；
        ///   - 不区分「增加人口 / 不增加人口」分组（原版会因此再次进入出问题的人口判定）；
        ///   - 不做「同类任务已存在则抑制」检查。
        /// 目标是「玩家触发清剿令后一定有事可做」，因此把稳定性放在还原度之前。
        /// </summary>
        private static QuestScriptDef PickFallbackQuest(float points, Map map, Pawn seedPawn)
        {
            var candidates = new List<QuestScriptDef>();

            foreach (QuestScriptDef def in DefDatabase<QuestScriptDef>.AllDefs)
            {
                if (def == null || !def.IsRootRandomSelected) continue;

                // 单个任务定义的 CanRun 可能因第三方数据抛异常，只跳过它自己，不影响其它候选
                bool canRun;
                try
                {
                    canRun = def.CanRun(points, map);
                }
                catch (Exception)
                {
                    canRun = false;
                }

                if (canRun) candidates.Add(def);
            }

            if (candidates.Count == 0) return null;

            // 用联机兼容随机数抽取，保证多人游戏主机/客户端选择一致
            return MPSafeRandom.SelectFromList(candidates, seedPawn, "QING_FallbackQuest");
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
        /// 【防御】sustainer（持续音效）不能直接 PlayOneShot（原版会报错）。
        ///         改用 TrySpawnSustainer：创建时会先播放其 sustainStartSound（如果有），随后立即 End 主体，等效一次性反馈音。
        /// </summary>
        private static void ExecuteSoundPlayReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (reward.soundDef == null || traitHolder == null || !traitHolder.Spawned || traitHolder.MapHeld == null) return;

            try
            {
                TargetInfo targetInfo = new TargetInfo(traitHolder.Position, traitHolder.MapHeld, false);

                // 持续音效不能作为 one-shot 播放
                if (reward.soundDef.sustain)
                {
                    Sustainer sustainer = reward.soundDef.TrySpawnSustainer(SoundInfo.InMap(targetInfo, MaintenanceType.PerFrame));
                    // 一次性反馈场景不需要持续主体：创建即已播放 start 音效，立刻结束主体即可
                    sustainer?.End();
                    return;
                }

                // 参考HediffComp_伤害触发器 / 护盾系统：直接传 TargetInfo 即可
                reward.soundDef.PlayOneShot(targetInfo);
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
                    if (!PassesOrganicsFilter(p, reward.affectOrganicsOnly)) continue;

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

                    // 技能等级：原版 TraitSet.GainTrait 不处理 skillGains。
                    // 原版只在两处显式应用：生成期（PawnGenerator.FinalLevelOfSkill 把它算进初始等级公式）
                    // 与成长时刻（ChoiceLetter_GrowthMoment 在 GainTrait 之后调用 ApplySkillGainFromTrait）。
                    // 运行期通过事件/奖励获得特性，必须与"成长时刻"保持一致，否则特性标注的技能加成不生效，
                    // 而移除侧（特性移除剂/特性提取剂/角色编辑器）会照常扣减，表现为"删除时倒扣本来有的技能等级"。
                    TraitUtility.ApplySkillGainFromTrait(target, trait);

                    // 强制热情：原版同样不由 GainTrait 处理，这里与模组既有约定保持一致
                    // （角色编辑器补丁 / 特性提取剂均为"只提升一层热情，上限 Major"）
                    ApplyForcedPassions(target, trait);

                    LogUtil.Message($"[QING_Traits] 特性获得: {target.LabelShort} - {reward.traitDef.label} (degree={reward.traitDegree})");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 特性给予异常 ({target?.LabelShort ?? "null"}): {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 随机特性奖励：从候选池（或全游戏特性库）中确定性随机抽取并给予若干特性。
        ///
        /// 【为何直接吃 traitHolder 而不走 ResolveTargets】
        /// 本奖励的主要使用场景是「死亡时触发」（死亡效果管理器），此刻 pawn 已处于 Dead 状态。
        /// 目标解析层与 TraitGive 的执行守卫都会跳过 Dead 的 Pawn，走解析会被整条吞掉；
        /// 因此这里与 CorpseRise / Divide 保持一致，直接以 traitHolder 为唯一目标。
        ///
        /// 【为何必须用 MPSafeRandom】
        /// 抽取结果会永久改变角色数据。多人游戏中若使用 UnityEngine.Random / RandomElement，
        /// 各客户端会抽到不同特性而失同步；MPSafeRandom 用「pawn + context + index」生成确定性序列，
        /// 保证所有客户端在同一次事件里抽到同一个结果。
        /// context 由配置的 traitRandomSalt 提供，多轮抽取时以轮次序号作为 index。
        ///
        /// 【与原 DeathCyclePatcher（死境循环）的关系】
        /// 抽取与过滤逻辑自 DeathCyclePatcher_死境循环.cs 的 ProcessDeathCycle 迁移而来，
        /// 原有的五条过滤规则全部保留：
        ///   ① 排除指定 defName（原为硬编码排除 QING_SJXH，现由 traitRandomExcludeDefNames 配置）
        ///   ② 排除角色已有的特性
        ///   ③ 排除 degreeDatas 为空的特性
        ///   ④ 排除 defName 以 QING_KB_ 开头的空白特性（可配置，默认开）
        ///   ⑤ 等级只在 commonality &gt; 0 的候选中抽取
        /// 同时补齐了原实现缺失的两项：GainTrait 之后的技能加成 / 强制热情应用（与 TraitGive 对齐），
        /// 以及抽取异常时的兜底日志。
        /// </summary>
        /// <param name="reward">奖励配置</param>
        /// <param name="traitHolder">特性持有者（死亡场景下允许已 Dead）</param>
        private static void ExecuteTraitRandomReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            // 防御性空值检查：story / traits 缺失的角色（动物、机械族、异常实体等）无法承载特性
            if (traitHolder?.story?.traits == null) return;

            int count = Mathf.Max(1, reward.traitRandomCount);
            string salt = reward.traitRandomSalt.NullOrEmpty() ? "TraitRandom" : reward.traitRandomSalt;

            // 池优先：配置了 traitRandomPoolKey 就交给特性池系统，
            // 旧字段 traitRandomFromAll / traitRandomPool 退化为「交集」约束（见 BuildTraitRandomPoolFilter）
            bool usePool = !reward.traitRandomPoolKey.NullOrEmpty();
            Predicate<TraitPool.TraitPoolEntry> poolFilter = usePool
                ? BuildTraitRandomPoolFilter(reward)
                : null;

            for (int i = 0; i < count; i++)
            {
                // 每轮都重建候选池：上一轮刚获得的特性必须立刻从池中剔除，否则会重复给予
                Trait picked = null;

                if (usePool)
                {
                    // ---- 池分支 ----
                    // 池条目自带 (TraitDef, TraitDegreeData) 粒度，一次抽完，不再二次抽等级。
                    // context 里拼上轮次 i：DrawTrait 内部会再拼 "_0"，若不拼轮次，多轮抽取会共用同一路随机序列。
                    picked = TraitPool.TraitPoolQuery.DrawTrait(
                        traitHolder,
                        reward.traitRandomPoolKey,
                        reward.traitRandomFitMode,
                        salt + "_" + i,
                        0f,
                        poolFilter
                    );

                    if (picked == null)
                    {
                        // 抽不到：区分「池本身抽空」与「角色已饱和」两种情况，方便排查配置
                        LogUtil.Warning(
                            $"[QING_Traits] 随机特性奖励的池 {reward.traitRandomPoolKey} 抽不出候选" +
                            $"（池被筛空 / 在设置里被关闭 / 角色已拥有全部）: {traitHolder.LabelShort}"
                        );
                    }
                }
                else
                {
                    // ---- 旧分支：全库或显式候选列表，先抽 TraitDef 再抽 degree ----
                    List<TraitDef> candidates = BuildTraitRandomCandidates(reward, traitHolder);

                    if (candidates.Count == 0)
                    {
                        // 无可用特性：提示并终止后续抽取（沿用原死境循环的反馈行为）
                        Messages.Message(
                            "QING_RewardMessage_TraitRandom_None".Translate(traitHolder.LabelShort),
                            traitHolder,
                            MessageTypeDefOf.NeutralEvent
                        );
                        return;
                    }

                    TraitDef pickedDef = MPSafeRandom.SelectFromList(candidates, traitHolder, salt, i);
                    int degree = 0;

                    if (pickedDef != null && pickedDef.degreeDatas != null && pickedDef.degreeDatas.Count > 0)
                    {
                        // 等级只在 commonality > 0 的候选中抽取：commonality = 0 表示不参与自然生成的特殊等级
                        List<TraitDegreeData> validDegreeDatas = pickedDef.degreeDatas.Where(d => d.commonality > 0f).ToList();

                        if (validDegreeDatas.Count > 0)
                        {
                            // 等级抽取使用独立 context，避免与特性抽取共用同一路随机序列
                            TraitDegreeData degreeData = MPSafeRandom.SelectFromList(validDegreeDatas, traitHolder, salt + "_Degree", i);
                            degree = degreeData.degree;
                        }
                        // 所有等级 commonality 均为 0 时保留 degree = 0，仍然给予该特性（原实现行为）
                    }

                    if (pickedDef != null)
                    {
                        picked = new Trait(pickedDef, degree);
                    }
                }

                if (picked == null) continue;

                try
                {
                    traitHolder.story.traits.GainTrait(picked, false);

                    // 与 ExecuteTraitGiveReward 保持一致：原版 TraitSet.GainTrait 不处理 skillGains 与 forcedPassions，
                    // 运行期通过奖励获得特性时必须手动补齐，否则特性标注的技能加成 / 热情不生效。
                    TraitUtility.ApplySkillGainFromTrait(traitHolder, picked);
                    ApplyForcedPassions(traitHolder, picked);

                    AnnounceTraitGained(traitHolder, picked);

                    LogUtil.Message($"[QING_Traits] 随机特性获得: {traitHolder.LabelShort} - {picked.def.defName} (degree={picked.Degree})");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING_Traits] 随机特性给予异常 ({traitHolder.LabelShort}): {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 输出「获得随机特性」的玩家消息，池分支与旧分支共用。
        /// </summary>
        private static void AnnounceTraitGained(Pawn traitHolder, Trait trait)
        {
            if (trait?.def == null) return;

            string traitDisplayName = trait.LabelCap;
            int degree = trait.Degree;

            Messages.Message(
                degree != 0
                    ? "QING_RewardMessage_TraitRandom_GainedWithDegree".Translate(
                        traitHolder.LabelShort, traitDisplayName, degree.ToString())
                    : "QING_RewardMessage_TraitRandom_Gained".Translate(
                        traitHolder.LabelShort, traitDisplayName),
                traitHolder,
                MessageTypeDefOf.NeutralEvent
            );
        }

        /// <summary>
        /// 构建「池 ∩ 旧字段」的交集过滤器。
        /// </summary>
        /// <remarks>
        /// 【为什么是交集而不是覆盖】
        /// 主人定案的语义：池决定范围上限，旧字段只能进一步收窄，不能放宽。
        /// 这样历史 XML（只写了 traitRandomPool 白名单的奖励）在加上池 key 之后行为不会突变，
        /// 而新配置只写池 key 时（旧字段为空）交集退化为「什么都不限制」，等于纯池抽取。
        ///
        /// 【traitRandomFromAll 的处理】
        /// 该字段语义是「忽略 traitRandomPool、从全库随机」，因此它就是「不额外限制」，
        /// 与 traitRandomPool 同时存在时以它为宽（与旧实现里 `fromAll || pool == null` 的短路顺序一致）。
        /// </remarks>
        private static Predicate<TraitPool.TraitPoolEntry> BuildTraitRandomPoolFilter(TraitRewardConfig reward)
        {
            // 旧字段为空 / 显式要求全库 → 不额外限制，池自身就是范围
            // 下面读的旧字段带 [Obsolete]，兼容分支必须能编译，故关掉 CS0618。
#pragma warning disable CS0618 // 类型或成员已过时
            if (reward.traitRandomFromAll || reward.traitRandomPool == null || reward.traitRandomPool.Count == 0)
            {
                return null;
            }

            // 旧白名单非空 → 池里抽到的特性必须也在白名单中（逐条比对 TraitDef，不涉及 degree）
            List<TraitDef> whitelist = reward.traitRandomPool;
#pragma warning restore CS0618 // 类型或成员已过时
            return entry => entry.def != null && whitelist.Contains(entry.def);
        }


        /// <summary>
        /// 构建随机特性的候选池，应用配置的排除项与通用健全性规则。
        ///
        /// 【为何每次重建而不缓存】同一轮内刚获得的特性必须立刻从池中剔除，
        /// 且候选池依赖角色当前特性集合，缓存会带来不一致风险；
        /// 本奖励的触发频率极低（死亡等事件），重建开销可以接受。
        /// </summary>
        private static List<TraitDef> BuildTraitRandomCandidates(TraitRewardConfig reward, Pawn pawn)
        {
            // 候选来源：全库开关优先；否则使用显式配置的候选池
            // 下面读的旧字段带 [Obsolete]，兼容分支必须能编译，故关掉 CS0618。
#pragma warning disable CS0618 // 类型或成员已过时
            IEnumerable<TraitDef> source = (reward.traitRandomFromAll || reward.traitRandomPool == null || reward.traitRandomPool.Count == 0)
                ? (IEnumerable<TraitDef>)DefDatabase<TraitDef>.AllDefsListForReading
                : reward.traitRandomPool;

            List<string> excludeDefNames = reward.traitRandomExcludeDefNames;
#pragma warning restore CS0618 // 类型或成员已过时
            bool excludeBlank = reward.traitRandomExcludeBlankTraits;

            return source.Where(t =>
                t != null
                && !pawn.story.traits.HasTrait(t)
                && t.degreeDatas != null && t.degreeDatas.Count > 0
                && t.degreeDatas.Any(d => d.commonality > 0f)
                && (excludeDefNames == null || !excludeDefNames.Contains(t.defName))
                && (!excludeBlank || !t.defName.StartsWith("QING_KB_"))
            ).ToList();
        }

        /// <summary>
        /// 为目标应用特性配置的强制热情（forcedPassions）。
        /// 规则与角色编辑器补丁的 AddForcedPassions 保持一致：
        /// 只提升一层热情、上限 Passion.Major，避免覆盖玩家已有的更高热情。
        /// </summary>
        private static void ApplyForcedPassions(Pawn pawn, Trait trait)
        {
            if (pawn?.skills == null || trait?.def?.forcedPassions == null) return;

            foreach (var skillDef in trait.def.forcedPassions)
            {
                if (skillDef == null) continue;

                SkillRecord skill = pawn.skills.GetSkill(skillDef);
                if (skill != null && skill.passion < Passion.Major)
                {
                    skill.passion++;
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
            bool affectIncludeSelf = false,
            IEnumerable<Pawn> ritualParticipants = null,
            Pawn attacker = null)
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
                    // 如果有仪式参与者列表，则包含所有参与者
                    if (ritualParticipants != null && ritualParticipants.Any())
                    {
                        result.AddRange(ritualParticipants.Where(p => p != null && !p.Dead));
                    }
                    else
                    {
                        // 回退逻辑：只包含特性持有者和组织者
                        if (traitHolder != null)
                            result.Add(traitHolder);
                        if (organizer != null && organizer != traitHolder)
                            result.Add(organizer);
                    }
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
                    // 攻击者：由调用方（如伤害触发器）注入，此处返回该攻击者
                    // 应用 affectOrganicsOnly：排除机械族等无机生命（酸血反伤不应让机械体中毒）
                    if (attacker != null && !attacker.Dead && PassesOrganicsFilter(attacker, affectOrganicsOnly))
                        result.Add(attacker);
                    break;

                case TraitRewardTarget.LastAttacker:
                    // 最近一次攻击者：同攻击者上下文（伤害触发器等场景下与本次攻击者一致）
                    if (attacker != null && !attacker.Dead && PassesOrganicsFilter(attacker, affectOrganicsOnly))
                        result.Add(attacker);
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
                    if (!PassesOrganicsFilter(p, organicsOnly)) continue;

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

        /// <summary>
        /// 有机生物过滤：organicsOnly 为 true 时排除无机生命（机械族等，RaceProps.IsFlesh 为 false）。
        /// 统一供范围目标与 Attacker/LastAttacker 目标使用。
        /// </summary>
        private static bool PassesOrganicsFilter(Pawn pawn, bool organicsOnly)
        {
            if (!organicsOnly) return true;
            if (pawn?.RaceProps == null) return true;
            return pawn.RaceProps.IsFlesh;
        }

        #endregion

        #region ==================== 工具方法 ====================

        /// <summary>
        /// 解析特性在界面上的显示名称（供奖励描述与日志共用）
        /// RimWorld 的特性名称存放在 degreeDatas 中，TraitDef 顶层 label 常常为空，
        /// 直接读取 traitDef.label 会让奖励描述显示空白，故按 degree 取标签，
        /// 并依次回退到首个 degree 标签 / Def.LabelCap（label 为空时返回 defName，保证不出现空白）
        /// </summary>
        /// <param name="traitDef">特性定义</param>
        /// <param name="degree">特性等级（degreeDatas 中的 degree 值）</param>
        /// <returns>用于显示的特性名称，无法解析时返回 null</returns>
        private static string GetTraitDisplayLabel(TraitDef traitDef, int degree)
        {
            if (traitDef == null)
                return null;

            // 优先按配置的 degree 精确匹配，找不到则退回第一个 degree 数据
            if (!traitDef.degreeDatas.NullOrEmpty())
            {
                TraitDegreeData data = traitDef.degreeDatas.FirstOrDefault(d => d.degree == degree)
                                       ?? traitDef.degreeDatas[0];
                if (data != null && !data.label.NullOrEmpty())
                    return data.label;
            }

            // 最终回退：Def.LabelCap（label 为空时返回 defName，保证不出现空白）
            return traitDef.LabelCap;
        }

        /// <summary>
        /// 生成单个奖励的统一短标签（所有组件共用，词条统一收敛于 QING_RewardLabels.xml）
        /// 新增奖励类型时只需在此补充一个 case，所有组件（伤害触发/事件计数/周期效果/护盾/死亡效果等）自动生效，
        /// 无需再到各组件修改标签逻辑。
        /// 返回 null 表示该类型不在状态栏展示（如 SoundPlay 纯反馈音效）。
        /// </summary>
        public static string GetRewardLabel(TraitRewardConfig reward)
        {
            if (reward == null || !reward.IsValid) return null;

            switch (reward.rewardType)
            {
                // ===== 施加状态（Hediff）=====
                case TraitRewardType.Hediff:
                {
                    string hediffName = reward.hediffDef?.label ?? reward.hediffDef?.defName ?? "QING_Unknown".Translate();
                    string suffix = "";
                    // 动态时长后缀（秒）
                    if (reward.hediffDuration > 0)
                        suffix += (string)"QING_RewardLabel_HediffDuration".Translate((reward.hediffDuration / 60f).ToString("F0"));
                    // 非默认堆叠模式后缀
                    if (reward.hediffStackMode != HediffStackMode.Refresh)
                    {
                        string modeLabel = reward.hediffStackMode switch
                        {
                            HediffStackMode.Accumulate => (string)"QING_RewardLabel_StackMode_Accumulate".Translate(),
                            HediffStackMode.Reset => (string)"QING_RewardLabel_StackMode_Reset".Translate(),
                            _ => (string)"QING_RewardLabel_StackMode_Refresh".Translate()
                        };
                        suffix += (string)"QING_RewardLabel_HediffStackMode".Translate(modeLabel);
                    }
                    return (string)"QING_RewardLabel_Hediff".Translate(hediffName) + suffix;
                }

                // ===== 心情（Mood）=====
                case TraitRewardType.Mood:
                {
                    string thoughtLabel = !reward.thoughtDef.NullOrEmpty()
                        ? DefDatabase<ThoughtDef>.GetNamedSilentFail(reward.thoughtDef)?.label ?? reward.thoughtDef
                        : "QING_Unknown".Translate();
                    return (string)"QING_RewardLabel_Mood".Translate(thoughtLabel, reward.moodMultiplier);
                }

                // ===== 获得物品（SpawnItem）=====
                case TraitRewardType.SpawnItem:
                    return reward.thingDef != null
                        ? (string)"QING_RewardLabel_SpawnItem".Translate(reward.thingDef.label, reward.stackCount)
                        : (string)"QING_Unknown".Translate();

                // ===== 触发事件（Incident）=====
                case TraitRewardType.Incident:
                {
                    string incidentLabel = !reward.incidentDef.NullOrEmpty()
                        ? DefDatabase<IncidentDef>.GetNamedSilentFail(reward.incidentDef)?.label ?? reward.incidentDef
                        : (string)"QING_Unknown".Translate();
                    return (string)"QING_RewardLabel_Incident".Translate(incidentLabel);
                }

                // ===== 自定义效果（Custom）=====
                case TraitRewardType.Custom:
                {
                    float radius = reward.radius > 0f ? reward.radius : 3f;
                    return reward.customEffectId switch
                    {
                        "QING_ExtinguishExplosion" => (string)"QING_RewardLabel_Custom_ExtinguishExplosion".Translate(radius.ToString("F0")),
                        "QING_SmokeExplosion" => (string)"QING_RewardLabel_Custom_SmokeExplosion".Translate(radius.ToString("F0")),
                        "QING_EmpExplosion" => (string)"QING_RewardLabel_Custom_EmpExplosion".Translate(radius.ToString("F0")),
                        "QING_ConvertToRitualIdeo" => (string)"QING_RewardLabel_Custom_ConvertToRitualIdeo".Translate(),
                        "QING_GiveRandomInspiration" => (string)"QING_RewardLabel_Custom_GiveRandomInspiration".Translate(),
                        _ => (string)"QING_RewardLabel_Custom".Translate(reward.customEffectId)
                    };
                }

                // ===== 文化发展点数 =====
                case TraitRewardType.DevelopmentPoints:
                    return (string)"QING_RewardLabel_DevelopmentPoints".Translate(reward.developmentPoints);

                // ===== 技能提升（SkillBoost）=====
                case TraitRewardType.SkillBoost:
                {
                    string skillName = (string)"QING_RewardLabel_SkillAll".Translate();
                    if (reward.targetSkills != null && reward.targetSkills.Count > 0)
                    {
                        var skillDef = DefDatabase<SkillDef>.GetNamedSilentFail(reward.targetSkills[0]);
                        if (skillDef != null) skillName = skillDef.label;
                    }
                    return (string)"QING_RewardLabel_SkillBoost".Translate(skillName + " +" + reward.skillBoostAmount);
                }

                // ===== 异常研究 =====
                case TraitRewardType.AnomalyResearch:
                    return (string)"QING_RewardLabel_AnomalyResearch".Translate(reward.anomalyResearchAmount);

                // ===== 植物催熟 =====
                case TraitRewardType.PlantMatureAll:
                    return reward.radius > 0f
                        ? (string)"QING_RewardLabel_PlantMatureRadius".Translate(reward.radius.ToString("F0"))
                        : (string)"QING_RewardLabel_PlantMature".Translate();

                // ===== 阵营好感 =====
                case TraitRewardType.FactionGoodwill:
                    return (string)"QING_RewardLabel_FactionGoodwill".Translate(
                        reward.factionGoodwillChange > 0 ? "+" + reward.factionGoodwillChange : reward.factionGoodwillChange.ToString());

                // ===== 刷新技能冷却 =====
                case TraitRewardType.AbilityCooldownRefresh:
                    return (string)"QING_RewardLabel_AbilityCooldownRefresh".Translate();

                // ===== 恢复精神力 =====
                case TraitRewardType.PsyfocusRestore:
                    return (string)"QING_RewardLabel_PsyfocusRestore".Translate();

                // ===== 移除状态（HediffRemove）=====
                case TraitRewardType.HediffRemove:
                    return reward.hediffDefToRemove != null
                        ? (string)"QING_RewardLabel_HediffRemove".Translate(reward.hediffDefToRemove.label)
                        : (string)"QING_Unknown".Translate();

                // ===== 爆炸（Explosion）=====
                case TraitRewardType.Explosion:
                    return (string)"QING_RewardLabel_Explosion".Translate(
                        reward.explosionRadius.ToString("F0"),
                        reward.explosionDamage);

                // ===== 授予能力（AbilityGive）=====
                case TraitRewardType.AbilityGive:
                    return reward.abilitiesToGive != null && reward.abilitiesToGive.Count > 0
                        ? (string)"QING_RewardLabel_AbilityGive".Translate(reward.abilitiesToGive.Count)
                        : (string)"QING_Unknown".Translate();

                // ===== 播放音效（SoundPlay）：纯反馈，不展示 =====
                case TraitRewardType.SoundPlay:
                    return null;

                // ===== 视觉效果（VisualEffect）=====
                case TraitRewardType.VisualEffect:
                    return (string)"QING_RewardLabel_VisualEffect".Translate(
                        reward.visualEffectType ?? "Gas",
                        reward.visualEffectRadius.ToString("F0"));

                // ===== 范围施加状态（HediffInRadius）=====
                case TraitRewardType.HediffInRadius:
                    return reward.hediffDef != null
                        ? (string)"QING_RewardLabel_HediffInRadius".Translate(reward.hediffDef.label, reward.targetRadius.ToString("F0"))
                        : (string)"QING_Unknown".Translate();

                // ===== 范围施加心情（MoodInRadius）=====
                case TraitRewardType.MoodInRadius:
                {
                    string thoughtLabel = !reward.thoughtDef.NullOrEmpty()
                        ? DefDatabase<ThoughtDef>.GetNamedSilentFail(reward.thoughtDef)?.label ?? reward.thoughtDef
                        : (string)"QING_Unknown".Translate();
                    return (string)"QING_RewardLabel_MoodInRadius".Translate(thoughtLabel, reward.moodMultiplier);
                }

                // ===== 治疗（Heal）=====
                case TraitRewardType.Heal:
                    return (string)"QING_RewardLabel_Heal".Translate();

                // ===== 获得血源质（HemogenGain）=====
                case TraitRewardType.HemogenGain:
                    if (reward.hemogenAmount > 0f)
                        return (string)"QING_RewardLabel_Hemogen".Translate(reward.hemogenAmount);
                    if (reward.hemogenPercentOfMax > 0f)
                        return (string)"QING_RewardLabel_HemogenPercent".Translate((reward.hemogenPercentOfMax * 100f).ToString("F0"));
                    return (string)"QING_RewardLabel_Hemogen".Translate(reward.hemogenAmount);

                // ===== 给予特性（TraitGive）=====
                case TraitRewardType.TraitGive:
                {
                    // 特性名取自 degreeDatas，避免顶层 label 为空时描述出现空白
                    string traitLabel = GetTraitDisplayLabel(reward.traitDef, reward.traitDegree);
                    return !traitLabel.NullOrEmpty()
                        ? (string)"QING_RewardLabel_TraitGive".Translate(traitLabel)
                        : (string)"QING_Unknown".Translate();
                }

                // ===== 移除特性（TraitRemove）=====
                case TraitRewardType.TraitRemove:
                {
                    // 特性名取自 degreeDatas，避免顶层 label 为空时描述出现空白
                    string traitLabel = GetTraitDisplayLabel(reward.traitDef, reward.traitDegree);
                    return !traitLabel.NullOrEmpty()
                        ? (string)"QING_RewardLabel_TraitRemove".Translate(traitLabel)
                        : (string)"QING_Unknown".Translate();
                }

                // ===== 随机特性（TraitRandom）=====
                // 抽取结果在配置阶段未知，只展示次数；实际获得什么由死亡/触发时刻决定
                case TraitRewardType.TraitRandom:
                    return (string)"QING_RewardLabel_TraitRandom".Translate(reward.traitRandomCount);

                // ===== 给予基因（GeneGive）=====
                case TraitRewardType.GeneGive:
                    return reward.geneDef != null
                        ? (string)"QING_RewardLabel_GeneGive".Translate(reward.geneDef.label)
                        : (string)"QING_Unknown".Translate();

                // ===== 随机基因（GeneRandom）=====
                case TraitRewardType.GeneRandom:
                    return (string)"QING_RewardLabel_GeneRandom".Translate(reward.geneRandomCount);

                // ===== 切换天气（Weather）=====
                case TraitRewardType.Weather:
                    return reward.weatherDef != null
                        ? (string)"QING_RewardLabel_Weather".Translate(reward.weatherDef.label)
                        : (string)"QING_Unknown".Translate();

                // ===== 武器升级（WeaponUpgrade）=====
                case TraitRewardType.WeaponUpgrade:
                {
                    string slotLabel = reward.weaponSlot == WeaponUpgradeSlot.Secondary
                        ? (string)"QING_RewardLabel_WeaponSlotSecondary".Translate()
                        : (string)"QING_RewardLabel_WeaponSlotPrimary".Translate();
                    return (string)"QING_RewardLabel_WeaponUpgrade".Translate(slotLabel, reward.weaponQualityLevels);
                }

                // ===== 进入下一阶段（NextStage）=====
                case TraitRewardType.NextStage:
                    return reward.nextStageHediffDef != null
                        ? (string)"QING_RewardLabel_NextStage".Translate(reward.nextStageHediffDef.label)
                        : (string)"QING_Unknown".Translate();

                // ===== 触发灵感（Inspiration）=====
                case TraitRewardType.Inspiration:
                    return reward.inspirationDef != null
                        ? (string)"QING_RewardLabel_Inspiration".Translate(reward.inspirationDef.label)
                        : (string)"QING_Unknown".Translate();

                // ===== 授予帝国荣誉（Honor）=====
                case TraitRewardType.Honor:
                    return (string)"QING_RewardLabel_Honor".Translate(reward.honorPoints);

                // ===== 尸体复苏（CorpseRise）=====
                case TraitRewardType.CorpseRise:
                {
                    string modeLabel = reward.corpseRiseMode switch
                    {
                        CorpseRiseMode.Resurrect => (string)"QING_RewardLabel_CorpseRise_Resurrect".Translate(),
                        CorpseRiseMode.Mutant => (string)"QING_RewardLabel_CorpseRise_Mutant".Translate(
                            DefDatabase<MutantDef>.GetNamedSilentFail(reward.corpseRiseMutantDefName)?.label
                            ?? reward.corpseRiseMutantDefName
                            ?? "???"),
                        _ => (string)"QING_RewardLabel_CorpseRise_Shambler".Translate()
                    };

                    // 延时后缀（秒），仅在配置了 corpseRiseDelayTicks 时展示
                    string delaySuffix = reward.corpseRiseDelayTicks > 0
                        ? (string)"QING_RewardLabel_CorpseRise_Delay".Translate(
                            (reward.corpseRiseDelayTicks / 60f).ToString("F0"))
                        : "";

                    return (string)"QING_RewardLabel_CorpseRise".Translate(modeLabel) + delaySuffix;
                }

                // ===== 死亡分裂（Divide）=====
                case TraitRewardType.Divide:
                {
                    string kindLabel = GetFirstResolvedPawnKindLabel(reward);
                    string countLabel = reward.dividePawnCount.min == reward.dividePawnCount.max
                        ? reward.dividePawnCount.min.ToString()
                        : reward.dividePawnCount.min + "~" + reward.dividePawnCount.max;
                    return (string)"QING_RewardLabel_Divide".Translate(kindLabel, countLabel);
                }

                default:
                    return reward.rewardType.ToString();
            }
        }

        public static void SendNotification(
            string messageText,
            string messageType,
            Pawn pawn,
            string letterTitleKey = null,
            string letterTextKey = null,
            string context = null,
            IEnumerable<Thing> itemLookTargets = null)
        {
            if (pawn == null) return;

            // 若本次奖励实际生成了物品，则把通知的 LookTargets 指向物品本身，
            // 玩家点击消息/信件即可跳转并高亮物品位置；否则回退指向角色本人。
            LookTargets lookTargets = null;
            if (itemLookTargets != null)
            {
                var validItems = itemLookTargets.Where(t => t != null && t.Spawned).ToList();
                if (validItems.Count > 0)
                    lookTargets = new LookTargets(validItems);
            }
            if (lookTargets == null)
                lookTargets = new LookTargets(pawn);

            if (!string.IsNullOrEmpty(messageText))
            {
                try
                {
                    string text = messageText.Replace("{PAWN_nameDef}", pawn.Name.ToStringShort)
                        .Replace("[PAWN_nameDef]", pawn.Name.ToStringShort)
                        .Replace("{PAWN_pronoun}", pawn.gender.GetPronoun())
                        .Replace("{PAWN_label}", pawn.LabelShort);

                    MessageTypeDef msgType = ResolveMessageType(messageType);

                    Messages.Message(text, lookTargets, msgType);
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

                    Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent, lookTargets);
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
                TryExecuteRitualEffectsForPawn(pawn, organizer, ritualDefName, map, allPawnsToCheck);
            }
        }

        private static void TryExecuteRitualEffectsForPawn(Pawn pawn, Pawn organizer, string ritualDefName, Map map, IEnumerable<Pawn> allParticipants = null)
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

                    // 收集本次奖励实际生成的物品，用于把通知定位到物品位置
                    var spawnedItems = new List<Thing>();
                    ExecuteRewardList(config.rewards, pawn, organizer, map, 0f, allParticipants, null, spawnedItems);
                    SendNotification(config.messageText, config.messageType, pawn, config.letterTitleKey, config.letterTextKey, ritualDefName, spawnedItems);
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

                    // 收集本次奖励实际生成的物品，用于把通知定位到物品位置
                    var spawnedItems = new List<Thing>();
                    ExecuteRewardList(config.rewards, pawn, pawn, pawn.Map, 0f, null, null, spawnedItems);

                    string messageText = !string.IsNullOrEmpty(config.messageText)
                        ? config.messageText
                            .Replace("{TITLE_label}", newTitle?.GetLabelFor(pawn.gender) ?? "")
                            .Replace("[TITLE_label]", newTitle?.GetLabelFor(pawn.gender) ?? "")
                        : null;

                    SendNotification(messageText, config.messageType, pawn, config.letterTitleKey, config.letterTextKey, newTitle?.label ?? "", spawnedItems);
                }
            }
        }

        #endregion

        #region ==================== 尸体/死亡类奖励执行器（CorpseRise / Divide） ====================
        // ==================================================================================
        // 一、尸体复苏 CorpseRise —— 死亡后站起来
        // ----------------------------------------------------------------------------------
        // 【设计要点】
        //  1. 触发时刻：HediffComp_DeathEffectManager.Notify_PawnDied。此时 pawn.Spawned == false，
        //     但 pawn.PositionHeld / MapHeld 仍有效，且 pawn.Corpse 已经落图。
        //  2. 「尸体是唯一资源」零冲突机制：复活由 ResurrectionUtility.TryResurrect 完成，
        //     它内部会先执行 corpse.InnerPawn = null; corpse.Destroy()，
        //     因此任何后来者只要检查 corpse?.InnerPawn == null 就会自然跳过 ——
        //     与 Alpha Genes 的 raise shambler 等第三方同类效果天然不叠加（原版 GasUtility 同款写法）。
        //  3. 无 DLC 安全：Anomaly 未激活时 Shambler / Mutant 模式静默跳过，绝不写红字；
        //     所有 Def 引用一律用 defName 字符串 + GetNamedSilentFail 运行期解析。
        // ==================================================================================

        /// <summary>
        /// 执行「尸体复苏」奖励（通用奖励 CorpseRise 入口）
        /// </summary>
        /// <param name="reward">奖励配置</param>
        /// <param name="traitHolder">死亡的角色（本奖励固定作用于死者本人）</param>
        public static void ExecuteCorpseRiseReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (reward == null || !reward.IsValid || traitHolder == null) return;

            CorpseRiseParams parms = CorpseRiseParams.FromConfig(reward);
            if (parms == null) return;

            // 地图与位置：优先取尸体（世界远行队等情况没有地图，直接跳过）
            Map map = traitHolder.Corpse?.MapHeld ?? traitHolder.MapHeld ?? traitHolder.Map;
            if (map == null) return;

            // 延时复苏：交给统一 Tick 调度器驱动的队列，尸体先静置一段时间再站起来
            if (reward.corpseRiseDelayTicks > 0)
            {
                GameComponent_QINGCorpseRiseManager.Enqueue(traitHolder, parms, reward.corpseRiseDelayTicks);
                return;
            }

            DoCorpseRise(traitHolder, parms);
        }

        /// <summary>
        /// 真正执行复苏（延时队列到点后也会调用这里，保证逻辑只有一份）
        /// </summary>
        /// <param name="pawn">待复苏的角色</param>
        /// <param name="parms">复苏参数快照</param>
        /// <returns>true 表示已处理（复苏成功或本来就无需处理）；false 表示被守卫拦下</returns>
        internal static bool DoCorpseRise(Pawn pawn, CorpseRiseParams parms)
        {
            if (pawn == null || parms == null) return false;

            // 【守卫 0】角色已经活着（例如被别的效果救活）→ 视为处理完毕
            if (!pawn.Dead) return true;

            // 【守卫 1】第三方冲突黑名单：身上有指定 Hediff 时主动退让
            if (parms.skipIfHediff != null && parms.skipIfHediff.Count > 0 && pawn.health?.hediffSet != null)
            {
                for (int i = 0; i < parms.skipIfHediff.Count; i++)
                {
                    string hediffName = parms.skipIfHediff[i];
                    if (string.IsNullOrEmpty(hediffName)) continue;
                    HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(hediffName);
                    if (hediffDef != null && pawn.health.hediffSet.HasHediff(hediffDef))
                    {
                        if (Qing_Mod.Settings?.ShowDebugLog == true)
                            LogUtil.Message($"[CorpseRise] {pawn.LabelShort} 命中冲突黑名单 {hediffName}，跳过复苏");
                        return false;
                    }
                }
            }

            // 【守卫 2】尸体是唯一资源：已被别人消耗 / 未落图 → 静默跳过（零冲突的核心）
            Corpse corpse = pawn.Corpse;
            if (corpse == null || corpse.Destroyed || corpse.InnerPawn == null) return false;
            if (corpse.MapHeld == null) return false;

            // 【守卫 3】模式环境可用性（缺 DLC 时静默跳过，不报错）
            if (!IsCorpseRiseModeAvailable(parms, pawn)) return false;

            bool success = false;
            switch (parms.mode)
            {
                case CorpseRiseMode.Resurrect:
                    {
                        // 普通原位复活：不留后遗症，核心功能任何环境可用
                        success = ResurrectionUtility.TryResurrect(pawn, new ResurrectionParams
                        {
                            noLord = true,
                            removeDiedThoughts = false,
                            invisibleStun = true
                        });
                        break;
                    }
                case CorpseRiseMode.Mutant:
                    {
                        // 先原位复活，再整体变异为指定变异体
                        MutantDef mutantDef = string.IsNullOrEmpty(parms.mutantDefName)
                            ? null
                            : DefDatabase<MutantDef>.GetNamedSilentFail(parms.mutantDefName);
                        if (mutantDef == null) return false;

                        success = ResurrectionUtility.TryResurrect(pawn, new ResurrectionParams
                        {
                            noLord = true,
                            removeDiedThoughts = false
                        });

                        // 变异体会自行处理装备与腐烂度（原版 SetFreshPawnAsMutant 行为）
                        if (success) MutantUtility.SetFreshPawnAsMutant(pawn, mutantDef);
                        break;
                    }
                default:
                    {
                        // 复苏为蹒跚者：走原版 MutantUtility，自带升起动画、音效与特效
                        // 原版 GasUtility 同款防重：已经是蹒跚者/变异体时不动手
                        if (ModsConfig.AnomalyActive
                            && !pawn.health.hediffSet.HasHediff(HediffDefOf.Shambler)
                            && MutantUtility.CanResurrectAsShambler(corpse, parms.ignoreIndoors))
                        {
                            Faction shamblerFaction = ResolveCorpseRiseFaction(parms, pawn);
                            MutantUtility.ResurrectAsShambler(pawn, parms.lifespanTicks, shamblerFaction);
                            success = true;
                        }
                        break;
                    }
            }

            if (!success) return false;

            // 附加奖励：额外基因（需 Biotech）
            if (!string.IsNullOrEmpty(parms.extraGeneName) && ModsConfig.BiotechActive && pawn.genes != null)
            {
                GeneDef geneDef = DefDatabase<GeneDef>.GetNamedSilentFail(parms.extraGeneName);
                if (geneDef != null) pawn.genes.AddGene(geneDef, true);
            }

            // 阵营归属：Shambler 模式已在 ResurrectAsShambler 内部处理，这里只兜底其余模式
            if (parms.mode != CorpseRiseMode.Shambler)
            {
                Faction faction = ResolveCorpseRiseFaction(parms, pawn);
                if (faction != null && pawn.Faction != faction) pawn.SetFaction(faction);
            }

            if (Qing_Mod.Settings?.ShowDebugLog == true)
                LogUtil.Message($"[CorpseRise] {pawn.LabelShort} 已按 {parms.mode} 模式复苏");

            return true;
        }

        /// <summary>
        /// 判断某种复苏模式在当前环境下是否可用（缺 DLC / 缺 Def 时返回 false，由调用方静默跳过）
        /// </summary>
        private static bool IsCorpseRiseModeAvailable(CorpseRiseParams parms, Pawn pawn)
        {
            // 强制要求 Anomaly 时统一拦截
            if (parms.requireAnomaly && !ModsConfig.AnomalyActive) return false;

            switch (parms.mode)
            {
                case CorpseRiseMode.Resurrect:
                    return true;                        // 核心功能，任何环境可用
                case CorpseRiseMode.Mutant:
                    if (!ModsConfig.AnomalyActive) return false;
                    return !string.IsNullOrEmpty(parms.mutantDefName)
                           && DefDatabase<MutantDef>.GetNamedSilentFail(parms.mutantDefName) != null;
                default:
                    return ModsConfig.AnomalyActive;    // Shambler 模式依赖 Anomaly
            }
        }

        /// <summary>
        /// 解析复苏后的阵营归属
        /// </summary>
        /// <param name="parms">复苏参数</param>
        /// <param name="pawn">死者</param>
        /// <returns>目标阵营；返回 null 表示「交给原版处理」</returns>
        private static Faction ResolveCorpseRiseFaction(CorpseRiseParams parms, Pawn pawn)
        {
            switch (parms.factionMode)
            {
                case CorpseRiseFaction.TraitHolder:
                    return pawn?.Faction;
                case CorpseRiseFaction.Player:
                    return Faction.OfPlayer;
                case CorpseRiseFaction.Hostile:
                    return FindRandomHostileFaction(pawn?.Faction ?? Faction.OfPlayer, pawn);
                case CorpseRiseFaction.FactionDef:
                    {
                        if (string.IsNullOrEmpty(parms.factionDefName)) return null;
                        FactionDef factionDef = DefDatabase<FactionDef>.GetNamedSilentFail(parms.factionDefName);
                        return factionDef == null ? null : Find.FactionManager.FirstFactionOfDef(factionDef);
                    }
                default:
                    return null;    // Default：蹒跚者走 MutantDef.defaultFaction，其余保持原阵营
            }
        }

        /// <summary>
        /// 随机挑一个与参照阵营敌对的派系（用于「分裂为敌对阵营的老鼠」这类配置）
        /// </summary>
        private static Faction FindRandomHostileFaction(Faction against, Pawn seedPawn)
        {
            Faction reference = against ?? Faction.OfPlayer;
            if (reference == null || Find.FactionManager == null) return null;

            List<Faction> candidates = [];
            foreach (Faction faction in Find.FactionManager.AllFactionsListForReading)
            {
                if (faction == null || faction.IsPlayer || faction.defeated) continue;
                if (faction.HostileTo(reference)) candidates.Add(faction);
            }

            // 联机兼容：替换 RandomElement，确保两端挑到同一个敌对派系
            return candidates.Count > 0
                ? MPSafeRandom.SelectFromList(candidates, seedPawn, "RandomHostileFaction")
                : null;
        }

        // ==================================================================================
        // 二、死亡分裂 Divide —— 死亡时炸出一群角色
        // ----------------------------------------------------------------------------------
        // 镜像原版 Verse/DeathActionWorker_Divide 的实现，但解除了「只能挂在 RaceProps.deathAction」
        // 的限制，改为可挂在特性 / 基因 / Hediff 上的通用奖励。
        // 分裂体阵营可配置：TraitHolder（与死者同阵营，原版行为）/ Entities（血肉兽阵营，
        // 与所有人敌对 = 不分敌我）/ Player / Hostile（随机敌对派系，例如海盗）/ FactionDef。
        // ==================================================================================

        /// <summary>
        /// 执行「死亡分裂」奖励（通用奖励 Divide 入口）
        /// </summary>
        public static void ExecuteDivideReward(TraitRewardConfig reward, Pawn deadPawn)
        {
            if (reward == null || !reward.IsValid || deadPawn == null) return;

            // 无 DLC 安全：要求 Anomaly 时直接跳过；未要求也会在飞扑/爆浆处自动降级
            if (reward.divideRequireAnomaly && !ModsConfig.AnomalyActive) return;

            // 尸体是唯一资源：已被复活等效果消耗则静默跳过
            Corpse corpse = deadPawn.Corpse;
            if (corpse == null || corpse.Destroyed || corpse.InnerPawn == null) return;

            Map map = corpse.MapHeld;
            if (map == null) return;
            IntVec3 position = corpse.PositionHeld;

            // 解析分裂体种类（缺失本体/DLC 的 defName 会被静默剔除）
            List<PawnKindDef> randomKinds = ResolvePawnKindList(reward.dividePawnKindOptions);
            List<PawnKindDef> forcedKinds = ResolvePawnKindList(reward.dividePawnKindAdditionalForced);
            if (randomKinds.Count == 0 && forcedKinds.Count == 0) return;

            Faction faction = ResolveDivideFaction(reward, deadPawn);
            List<Pawn> spawnedChildren = [];

            // ① 随机部分（原版 dividePawnCount + dividePawnKindOptions）
            if (randomKinds.Count > 0)
            {
                // 联机兼容：IntRange.RandomInRange 内部是 Rand.RangeInclusive，改为确定性随机
                int count = Mathf.Max(1, MPSafeRandom.RangeInclusive(
                    reward.dividePawnCount.min, reward.dividePawnCount.max, deadPawn, "DividePawnCount"));
                for (int i = 0; i < count; i++)
                {
                    // 联机兼容：替换 RandomElement，index 用循环变量 i，保证同一 tick 内每个分裂体抽到不同种类
                    Pawn child = GenerateDivideChild(
                        MPSafeRandom.SelectFromList(randomKinds, deadPawn, "DivideKindPick", i), faction, deadPawn);
                    if (child == null) continue;
                    SpawnDivideChild(child, deadPawn, position, map, reward);
                    spawnedChildren.Add(child);
                }
            }

            // ② 必定生成部分（原版 dividePawnKindAdditionalForced）
            for (int i = 0; i < forcedKinds.Count; i++)
            {
                Pawn child = GenerateDivideChild(forcedKinds[i], faction, deadPawn);
                if (child == null) continue;
                SpawnDivideChild(child, deadPawn, position, map, reward);
                spawnedChildren.Add(child);
            }

            // ③ 视觉：血肉爆浆（无 Anomaly 时降级为普通血污，绝不报错）
            if (reward.divideMeatSplatter)
            {
                // 联机兼容：同上，血污数量也用确定性随机
                int filthCount = Mathf.Max(1, MPSafeRandom.RangeInclusive(
                    reward.divideFilthCount.min, reward.divideFilthCount.max, deadPawn, "DivideFilthCount"));
                if (ModsConfig.AnomalyActive)
                {
                    FleshbeastUtility.MeatSplatter(filthCount, position, map, FleshbeastUtility.ExplosionSizeFor(deadPawn));
                    FilthMaker.TryMakeFilth(position, map, ThingDefOf.Filth_TwistedFlesh);
                }
                else
                {
                    for (int i = 0; i < filthCount; i++)
                        FilthMaker.TryMakeFilth(position, map, ThingDefOf.Filth_Blood);
                }
            }

            // ④ 消耗尸体（与「尸体复苏」互斥的机制根据：谁先动手谁生效）
            if (reward.divideDestroyCorpse && !corpse.Destroyed) corpse.Destroy();

            // ⑤ 敌对阵营且开启开关时，补建袭击 Lord
            //    【注意】死亡触发点已过 Pawn.Kill 的 Notify_PawnLost，GetLord() 恒为 null，
            //    原版 Divide 依赖的 prevLord 在此场景不可得，因此必须自己新建。
            if (reward.divideJoinAssaultLord && spawnedChildren.Count > 0
                && faction != null && !faction.IsPlayer && map.lordManager != null)
            {
                LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction), map, spawnedChildren);
            }

            if (Qing_Mod.Settings?.ShowDebugLog == true)
                LogUtil.Message($"[Divide] {deadPawn.LabelShort} 死亡分裂出 {spawnedChildren.Count} 个分裂体（阵营 {faction?.Name ?? "无"}）");
        }

        /// <summary>
        /// 解析分裂体阵营归属
        /// </summary>
        private static Faction ResolveDivideFaction(TraitRewardConfig reward, Pawn deadPawn)
        {
            switch (reward.divideFaction)
            {
                // 无阵营：返回 null。PawnGenerationRequest 的 faction 参数允许为 null，
                // 原版 WildAnimalSpawner 生成野生动物走的就是这条路径，不会报错。
                case DivideFaction.None:
                    return null;
                case DivideFaction.Entities:
                    // 血肉兽的传统归属：实体阵营，与所有人类派系敌对（即「不分敌我」）
                    return ModsConfig.AnomalyActive ? Faction.OfEntities : deadPawn?.Faction;
                case DivideFaction.Player:
                    return Faction.OfPlayer;
                case DivideFaction.Hostile:
                    return FindRandomHostileFaction(deadPawn?.Faction ?? Faction.OfPlayer, deadPawn) ?? deadPawn?.Faction;
                case DivideFaction.FactionDef:
                    {
                        if (string.IsNullOrEmpty(reward.divideFactionDefName)) return deadPawn?.Faction;
                        FactionDef factionDef = DefDatabase<FactionDef>.GetNamedSilentFail(reward.divideFactionDefName);
                        Faction faction = factionDef == null ? null : Find.FactionManager.FirstFactionOfDef(factionDef);
                        return faction ?? deadPawn?.Faction;
                    }
                default:
                    return deadPawn?.Faction;    // 与死者同阵营（原版行为）
            }
        }

        /// <summary>
        /// 把 defName 字符串列表解析成 PawnKindDef 列表（静默剔除解析失败的项）
        /// 【为何用字符串】XML 里直接写 Def 引用时，未安装对应 DLC/Mod 的玩家会在
        /// Def 加载阶段直接报红字；字符串 + GetNamedSilentFail 可以完全静默降级。
        /// </summary>
        private static List<PawnKindDef> ResolvePawnKindList(List<string> defNames)
        {
            List<PawnKindDef> result = [];
            if (defNames == null) return result;

            for (int i = 0; i < defNames.Count; i++)
            {
                string defName = defNames[i];
                if (string.IsNullOrEmpty(defName)) continue;

                PawnKindDef kindDef = DefDatabase<PawnKindDef>.GetNamedSilentFail(defName);
                if (kindDef != null) result.Add(kindDef);
            }

            return result;
        }

        /// <summary>
        /// 生成一个分裂体角色（与原版 Divide 相同的生成参数）
        /// </summary>
        private static Pawn GenerateDivideChild(PawnKindDef kindDef, Faction faction, Pawn parent)
        {
            if (kindDef == null) return null;

            try
            {
                PawnGenerationRequest request = new PawnGenerationRequest(
                    kindDef,
                    faction,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    allowDead: false,
                    allowDowned: false,
                    canGeneratePawnRelations: true,
                    mustBeCapableOfViolence: false,
                    fixedBiologicalAge: 0f);

                return PawnGenerator.GeneratePawn(request);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[Divide] 生成分裂体 {kindDef.defName} 失败: {ex}");
                return null;
            }
        }

        /// <summary>
        /// 把分裂体放到地图上（飞扑入场 / 记录母体来源 / 出生附加效果）
        /// 【顺序说明】Hediff 在地图落地前附加（Hediff 与位置无关，最安全）；
        /// 狂暴精神状态放在最后启动（此时 pawn 已进入地图，精神状态才能正常接管行为树）。
        /// </summary>
        private static void SpawnDivideChild(Pawn child, Pawn parent, IntVec3 position, Map map, TraitRewardConfig reward)
        {
            if (child == null || map == null) return;

            // ① 出生附加 Hediff（例如「狂暴症」Scaria）
            ApplyDivideChildHediffs(child, reward);

            GenSpawn.Spawn(child, position, map, WipeMode.VanishOrMoveAside);

            // 记录「从谁身上分裂出来」，供检视面板显示（Anomaly 专属组件，缺失时自动跳过）
            CompInspectStringEmergence emergence = child.TryGetComp<CompInspectStringEmergence>();
            if (emergence != null) emergence.sourcePawn = parent;

            // 飞扑入场：血肉兽式跳跃出场（无 Anomaly 时退化为原地生成）
            if (reward != null && reward.divideSpawnAsFlyer && ModsConfig.AnomalyActive)
            {
                try { FleshbeastUtility.SpawnPawnAsFlyer(child, map, position); }
                catch (Exception ex) { LogUtil.Error($"[Divide] 飞扑入场失败: {ex}"); }
            }

            // ② 强制猎杀状态（必须在 Spawn 之后：精神状态的寻敌逻辑依赖已进入地图的 pawn）
            ApplyDivideChildManhunter(child, reward);
        }

        /// <summary>
        /// 给分裂体附加配置里的 Hediff（defName 字符串解析，失败静默跳过，已有同款则跳过）
        /// </summary>
        private static void ApplyDivideChildHediffs(Pawn child, TraitRewardConfig reward)
        {
            if (child == null || child.health == null) return;

            List<string> defNames = reward?.divideAddHediffDefs;
            if (defNames == null || defNames.Count == 0) return;

            for (int i = 0; i < defNames.Count; i++)
            {
                string defName = defNames[i];
                if (string.IsNullOrEmpty(defName)) continue;

                // 缺 DLC / 缺 Mod 时返回 null，静默跳过（与 dividePawnKindOptions 一致的处理）
                HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
                if (hediffDef == null) continue;

                // 幂等：已经带上了就不再叠加（避免同一 tick 内多次附加导致堆叠异常）
                if (child.health.hediffSet != null && child.health.hediffSet.HasHediff(hediffDef, false)) continue;

                try
                {
                    child.health.AddHediff(hediffDef);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[Divide] 给分裂体附加 Hediff {defName} 失败: {ex}");
                }
            }
        }

        /// <summary>
        /// 让分裂体出生即进入猎杀状态（无敌意阵营时的「狂暴」实现）
        /// 【为何不用 Hediff_Scaria 自动触发】1.7 的 Verse.Hediff_Scaria.TickInterval 只在
        /// 「pawn.IsAnimal && pawn.Faction != null」时自动启动狂暴；无阵营动物会被这条判断漏掉，
        /// 所以这里显式启动。状态选择交回原版 PawnUtility.ManhunterStateFor：
        /// 身上有 Scaria → ManhunterPermanent（永久，直到 5 天后力竭而死）；否则 → Manhunter。
        /// </summary>
        private static void ApplyDivideChildManhunter(Pawn child, TraitRewardConfig reward)
        {
            if (reward == null || !reward.divideForceManhunter) return;
            if (child == null || child.Dead || child.mindState?.mentalStateHandler == null) return;

            // 人类走「狂暴」，动物走「猎杀」——动物用原版 ManhunterStateFor 判定：
            // 身上有 Scaria → ManhunterPermanent（永久），否则 → Manhunter。
            MentalStateDef stateDef = child.RaceProps.Animal
                ? PawnUtility.ManhunterStateFor(child)
                : MentalStateDefOf.BerserkPermanent;
            if (stateDef == null) return;

            try
            {
                child.mindState.mentalStateHandler.TryStartMentalState(
                    stateDef,
                    reason: null,
                    forced: true,
                    forceWake: true,
                    causedByMood: false,
                    otherPawn: null,
                    transitionSilently: true);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[Divide] 启动分裂体猎杀状态失败: {ex}");
            }
        }

        /// <summary>
        /// 取第一个能解析出的分裂体名称，用于状态标签显示
        /// </summary>
        private static string GetFirstResolvedPawnKindLabel(TraitRewardConfig reward)
        {
            if (reward == null) return "";

            string raw = FirstNonEmpty(reward.dividePawnKindOptions);
            PawnKindDef kindDef = string.IsNullOrEmpty(raw) ? null : DefDatabase<PawnKindDef>.GetNamedSilentFail(raw);
            if (kindDef != null) return kindDef.LabelCap.ToString();

            raw = FirstNonEmpty(reward.dividePawnKindAdditionalForced);
            kindDef = string.IsNullOrEmpty(raw) ? null : DefDatabase<PawnKindDef>.GetNamedSilentFail(raw);
            if (kindDef != null) return kindDef.LabelCap.ToString();

            // 未安装对应 DLC/Mod 时退回 defName 原文，至少不显示空白
            return raw ?? "";
        }

        /// <summary>
        /// 取列表中第一个非空字符串
        /// </summary>
        private static string FirstNonEmpty(List<string> list)
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (!string.IsNullOrEmpty(list[i])) return list[i];
            }
            return null;
        }

        #endregion
    }
}