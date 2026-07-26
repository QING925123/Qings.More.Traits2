using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    public static class QING_TraitRewardExecutor
    {
        #region ==================== 通用奖励执行入口 ====================

        /// <summary>
        /// 通用奖励执行入口：按顺序执行奖励列表中的所有奖励
        /// </summary>
        public static void ExecuteRewardList(List<TraitRewardConfig> rewards, Pawn traitHolder, Pawn organizer, Map map)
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
                            var targets = ResolveTargets(reward.target, traitHolder, organizer, map);
                            ExecuteHediffReward(reward, targets);
                            break;

                        case TraitRewardType.Mood:
                            if (reward.target == TraitRewardTarget.None) break;
                            var moodTargets = ResolveTargets(reward.target, traitHolder, organizer, map);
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
                                ? new List<Pawn>()
                                : ResolveTargets(reward.target, traitHolder, organizer, map);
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
                            ExecuteAbilityCooldownRefreshReward(reward, traitHolder);
                            break;

                        case TraitRewardType.PsyfocusRestore:
                            ExecutePsyfocusRestoreReward(reward, traitHolder);
                            break;

                        case TraitRewardType.Custom:
                            ExecuteCustomReward(reward, traitHolder);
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
                                : ResolveTargets(reward.target, traitHolder, organizer, map);
                            ExecuteHediffReward(reward, targets);
                            break;

                        case TraitRewardType.Mood:
                            if (reward.target == TraitRewardTarget.None) break;
                            var moodTargets = reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                ? ritualParticipants
                                : ResolveTargets(reward.target, traitHolder, organizer, map);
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
                                ? new List<Pawn>()
                                : (reward.target == TraitRewardTarget.AllParticipants && ritualParticipants != null
                                    ? ritualParticipants
                                    : ResolveTargets(reward.target, traitHolder, organizer, map));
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
                            ExecuteAbilityCooldownRefreshReward(reward, traitHolder);
                            break;

                        case TraitRewardType.PsyfocusRestore:
                            ExecutePsyfocusRestoreReward(reward, traitHolder);
                            break;

                        case TraitRewardType.Custom:
                            ExecuteCustomReward(reward, traitHolder);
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

        private static void ExecuteHediffReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.hediffDef == null || targets == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead) continue;

                Hediff hediff = HediffMaker.MakeHediff(reward.hediffDef, target);

                if (reward.hediffSeverity >= 0f)
                    hediff.Severity = reward.hediffSeverity;

                if (reward.hediffDuration > 0)
                {
                    var compDisappears = hediff.TryGetComp<HediffComp_Disappears>();
                    if (compDisappears != null)
                        compDisappears.ticksToDisappear = reward.hediffDuration;
                }

                target.health.AddHediff(hediff);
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

            Thing thing = ThingMaker.MakeThing(reward.thingDef);
            thing.stackCount = reward.stackCount;

            InitializeBookContent(thing, reward.quality);

            GenDrop.TryDropSpawn(
                thing,
                spawnCell,
                map,
                ThingPlaceMode.Near,
                out _);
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

            if (!Rand.Chance(reward.incidentChance)) return;

            IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(reward.incidentDef);
            if (incident == null)
            {
                LogUtil.Warning($"[QING_Traits] 未找到 IncidentDef: {reward.incidentDef}");
                return;
            }

            IncidentCategoryDef categoryDef = null;
            if (!string.IsNullOrEmpty(reward.incidentCategory))
            {
                categoryDef = DefDatabase<IncidentCategoryDef>.GetNamedSilentFail(reward.incidentCategory);
            }
            categoryDef ??= IncidentCategoryDefOf.ThreatSmall;

            var incidentParms = StorytellerUtility.DefaultParmsNow(categoryDef, map);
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

            KnowledgeCategoryDef categoryDef;
            string categoryKey = reward.knowledgeCategory?.Trim().ToLowerInvariant();

            switch (categoryKey)
            {
                case "advanced":
                    categoryDef = KnowledgeCategoryDefOf.Advanced;
                    break;
                default:
                    categoryDef = KnowledgeCategoryDefOf.Basic;
                    break;
            }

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

        private static void ExecuteAbilityCooldownRefreshReward(TraitRewardConfig reward, Pawn traitHolder)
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

        private static void ExecutePsyfocusRestoreReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (traitHolder == null || traitHolder.Dead || traitHolder.psychicEntropy == null) return;

            float currentPsyfocus = traitHolder.psychicEntropy.CurrentPsyfocus;
            float restoreAmount = 1f - currentPsyfocus;

            if (restoreAmount > 0f)
            {
                traitHolder.psychicEntropy.OffsetPsyfocusDirectly(restoreAmount);
                LogUtil.Message($"[QING_Traits] 精神力已恢复 (Pawn: {traitHolder.LabelShort}, 恢复量: {(restoreAmount * 100f):F1}%)");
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

        #endregion

        #region ==================== 目标解析 ====================

        public static List<Pawn> ResolveTargets(
            TraitRewardTarget targetType,
            Pawn traitHolder,
            Pawn organizer,
            Map map)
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
            }

            return result;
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