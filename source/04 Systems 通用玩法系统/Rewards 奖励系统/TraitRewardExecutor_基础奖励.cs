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
    internal static partial class QING_TraitRewardExecutor
    {
        // ─────────────────────────────────────────────────────────────
        // 由 TraitRewardExecutor_通用奖励执行器.cs（原 3701 行）按区段拆出。
        // 本文件：基础奖励实现——状态(Hediff)/心情/生成物品/事件/发展点/技能/
        // 异象研究/植物催熟/派系好感/能力冷却/灵能恢复/自定义/随机任务。
        // 拆分方式为 partial 同一类型：private 成员跨文件仍可互访，
        // 因此本次拆分未改动任何可见性、控制流与业务逻辑。
        // ─────────────────────────────────────────────────────────────


        // ==================== 基础奖励实现（状态/物品/事件/技能/植物/好感/任务） ====================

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
                LogUtil.Warning($"未找到 ThoughtDef: {reward.thoughtDef}");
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

        // 存档原有的叙事者模组缺失时，难度可能仍在，但原版计算威胁点数会解引用空的 def。
        private static bool CanCalculateThreatPoints(string source)
        {
            var storyteller = Find.Storyteller;
            if (storyteller?.difficulty != null && storyteller.def?.pointsFactorFromDaysPassed != null)
                return true;

            LogUtil.WarningOnce($"[TraitReward] 叙事者或其威胁点数配置缺失，已跳过本次 {source}。请检查叙事者模组并在游戏选项中重新选择故事叙述者。", 908302);
            return false;
        }

        private static bool ExecuteIncidentReward(TraitRewardConfig reward, Map map)
        {
            if (map == null || string.IsNullOrEmpty(reward.incidentDef)) return false;

            // P0修复：改用联机兼容的确定性随机判定。这里优先用地图第一个殖民者作为稳定pawn上下文（找不到则为null，退化为tick+context仍然跨端一致）
            Pawn stablePawn = map?.mapPawns?.FreeColonists?.FirstOrDefault();
            if (!MPSafeRandom.Chance(reward.incidentChance, stablePawn, "RewardIncident_" + reward.incidentDef)) return false;

            IncidentDef incident = DefDatabase<IncidentDef>.GetNamedSilentFail(reward.incidentDef);
            if (incident == null)
            {
                LogUtil.Warning($"未找到 IncidentDef: {reward.incidentDef}");
                return false;
            }

            var storyteller = Find.Storyteller;
            if (storyteller?.difficulty == null)
            {
                LogUtil.WarningOnce($"[TraitReward] 叙事者或难度缺失，已跳过本次 {incident.defName}。请在游戏选项中重新选择故事叙述者。", 908303);
                return false;
            }

            IncidentParms incidentParms;
            if (incident.defName == "SolarFlare")
            {
                // 耀斑导体每三天触发世界事件，跳过叙事者的自然重触发间隔。
                // 仍走 TryFire，由原版检查已有耀斑和世界状态互斥。
                if (incident.category.needsParmsPoints && !CanCalculateThreatPoints(incident.defName)) return false;
                incidentParms = StorytellerUtility.DefaultParmsNow(incident.category, Find.World);
                incidentParms.forced = true;
            }
            else if (reward.incidentParms != null)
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

                if (categoryDef.needsParmsPoints && !CanCalculateThreatPoints(incident.defName)) return false;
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

            return storyteller.TryFire(new FiringIncident(incident, null, incidentParms));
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
                    LogUtil.Warning("无法找到 Ideo.development 字段");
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
                    LogUtil.Warning("无法找到 development.points 字段");
                    return;
                }

                int oldPoints = (int)pointsField.GetValue(developmentObj);
                int reformCount = reformCountField != null ? (int)reformCountField.GetValue(developmentObj) : 0;

                int pointsNeededForReform = Math.Min(10 + 2 * reformCount, 20);
                int newPoints = Math.Min(oldPoints + reward.developmentPoints, pointsNeededForReform);
                bool canReform = newPoints >= pointsNeededForReform;

                pointsField.SetValue(developmentObj, newPoints);

                LogUtil.Message($"发展点数变化: {oldPoints} → {newPoints} (+{reward.developmentPoints}) | " +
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
                LogUtil.Error($"发展点数奖励执行异常: {ex}");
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
                                LogUtil.Message($"技能经验: {target.LabelShort} - {skillDef.label} +{amount}");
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
                                    LogUtil.Message($"技能提升: {target.LabelShort} - {skillDef.label} " +
                                              $"{oldLevel} → {skill.Level} (+{amount})");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Warning($"技能提升异常 ({skillDef?.defName ?? "unknown"}): {ex}");
                    }
                }

                MoteMaker.MakeAttachedOverlay(target, DefDatabase<ThingDef>.GetNamedSilentFail("Mote_ResurrectFlash"), Vector3.zero);
            }
        }

        private static void ExecuteAnomalyResearchReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (!ModsConfig.AnomalyActive)
            {
                LogUtil.Warning("异常研究点数奖励执行失败：Anomaly DLC 未激活！");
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
                LogUtil.Message($"异常研究点数: +{amount} {categoryName}" +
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
                LogUtil.Error($"异常研究点数奖励执行异常: {ex}");
            }
        }

        private static void ExecutePlantMatureAllReward(TraitRewardConfig reward, Pawn traitHolder, Map map)
        {
            if (map == null)
            {
                LogUtil.Warning("植物催熟奖励执行失败：地图为空！");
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

            LogUtil.Message($"植物催熟(半径{radius}格): 处理 {totalCount} 株植物，{maturedCount} 株完全成熟" +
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

            LogUtil.Message($"植物催熟(全图): 处理 {totalCount} 株植物，{maturedCount} 株完全成熟" +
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

            LogUtil.Message($"阵营好感度变化: 影响 {affectedCount} 个阵营, 变化量 {goodwillChange}");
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
                LogUtil.Message($"技能冷却已刷新 (Pawn: {traitHolder.LabelShort}, 刷新数量: {refreshedCount})");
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
                LogUtil.Message($"精神力已恢复 (Pawn: {traitHolder.LabelShort}, 恢复量: {restoreAmount * 100f:F1}%)");
            }
        }

        private static bool ExecuteCustomReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (string.IsNullOrEmpty(reward.customEffectId)) return false;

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
                    return ExecuteGenerateRandomQuestReward(reward, traitHolder);
            }
            // 其余自定义效果沿用原有通知规则。
            return true;
        }

        /// <summary>
        /// 生成自然随机任务奖励（清剿令/密文猎手专用 Custom 效果）
        /// 复用原版自然随机任务选择器：从全库（原版+DLC+本Mod投放）按权重抽取一个可运行任务，
        /// 生成后任务系统会自动弹出"任务到达"信件（QuestUtility 内部处理，无需额外 UI 文本）。
        /// </summary>
        private static bool ExecuteGenerateRandomQuestReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            // 防御性空值检查：持有者必须存在且位于某个地图上
            if (traitHolder == null || traitHolder.MapHeld == null) return false;

            Map map = traitHolder.MapHeld;

            // 任务点数：默认取当前叙事者威胁点数，与自然随机任务难度曲线一致
            if (reward.questPoints <= 0f && !CanCalculateThreatPoints("清剿令")) return false;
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
                    $"清剿令译解：原版自然随机任务选择器抛出 {ex.GetType().Name}（{ex.Message}），" +
                    "已改走降级任务池。该异常通常来自存档中既有任务的空引用数据，与本 Mod 无关。");
                chosen = PickFallbackQuest(points, map, traitHolder);
            }

            if (chosen == null)
            {
                LogUtil.Warning("清剿令译解：当前没有可生成的自然随机任务，本次触发落空。");
                return false;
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
                    $"清剿令译解：任务 {chosen.defName} 生成失败（{ex.GetType().Name}: {ex.Message}），本次触发落空。");
                return false;
            }

            if (quest == null) return false;

            // 非隐藏任务且定义允许时，发送"任务到达"信件（原版机制，自动本地化）
            if (!quest.hidden && chosen.sendAvailableLetter)
            {
                QuestUtility.SendLetterQuestAvailable(quest);
            }

            LogUtil.Message($"清剿令译解成功：为殖民地生成了随机任务 {chosen.defName} (points={points:F0})");
            return true;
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
                catch (System.Exception ex)
                {
                    LogUtil.ErrorOnce(ex);
                    canRun = false;
                }

                if (canRun) candidates.Add(def);
            }

            if (candidates.Count == 0) return null;

            // 用联机兼容随机数抽取，保证多人游戏主机/客户端选择一致
            return MPSafeRandom.SelectFromList(candidates, seedPawn, "QING_FallbackQuest");
        }

    }
}
