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
        // 本文件：扩展奖励——激励/荣誉/移除状态/爆炸/赋予能力/音效/视觉特效
        // （含 VisualHelper 四件套）/范围状态/范围心情/治疗/血源质。
        // 拆分方式为 partial 同一类型：private 成员跨文件仍可互访，
        // 因此本次拆分未改动任何可见性、控制流与业务逻辑。
        // ─────────────────────────────────────────────────────────────


        // ==================== 状态、音画与范围效果实现 ====================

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
                LogUtil.Warning("帝国荣誉奖励执行失败：Royalty DLC 未激活！");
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
                    LogUtil.Message($"帝国荣誉: {target.LabelShort} +{reward.honorPoints}");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"帝国荣誉奖励异常 ({target?.LabelShort ?? "null"}): {ex}");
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

                QingDeathFxAPI.Play(reward.deathFx, map, center);
                LogUtil.Message($"奖励爆炸：位置 {center}, 半径 {reward.explosionRadius:F1}, 伤害 {reward.explosionDamage}");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"爆炸奖励执行异常: {ex}");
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
                LogUtil.Warning($"音效播放异常: {ex}");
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

            string effectType = (reward.visualEffectType ?? "Gas").ToLowerInvariant();
            float intensity = Mathf.Max(0.1f, reward.visualEffectIntensity);

            try
            {
                switch (effectType)
                {
                    case "sequence":
                        QingDeathFxAPI.Play(reward.deathFx, map, position);
                        break;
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
                            LogUtil.Warning("视觉效果(Custom)：需要指定 effecterDef 或 filthDef");
                        break;

                    default:
                        LogUtil.Warning($"视觉效果：未知类型 {effectType}");
                        break;
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"视觉效果奖励执行异常: {ex}");
            }
        }

        // ----- 视觉效果辅助方法（复用自DeathEffect_Visual） -----
        private static void VisualHelper_CreateEffecterRange(IntVec3 position, Map map, string defName, float radius, float duration, float intensity)
        {
            EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamed(defName, false);
            if (effecterDef == null)
            {
                VisualHelper_CreateParticle(position, map, radius, intensity);
                LogUtil.Warning($"未找到 EffecterDef: {defName}，退化为粒子效果");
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
            LogUtil.Message($"视觉Effecter范围：{defName} × {count}");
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
                LogUtil.Warning($"未找到 FilthDef: {defName}，退化为粒子效果");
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
            LogUtil.Message($"视觉Filth：{defName} × {count}");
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
                LogUtil.Message($"范围内施加Hediff: {reward.hediffDef.label} → {affected} 个目标 (R={reward.targetRadius:F1})");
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
                LogUtil.Warning($"范围内心情奖励：未找到 ThoughtDef: {reward.thoughtDef}");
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
                LogUtil.Message($"范围内心情: {thoughtDef.label} → {affected} 个小人 (R={reward.targetRadius:F1})");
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
                    LogUtil.Warning($"治疗奖励异常 ({target.LabelShort}): {ex}");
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
                LogUtil.Warning("血源质奖励执行失败：Biotech DLC 未激活！");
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
                    LogUtil.Warning("血源质奖励：未找到 HemogenComp 类型");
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
                    LogUtil.Warning("血源质奖励：未找到 Pawn_GeneTracker 中的 HemogenComp 字段");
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
                    LogUtil.Warning("血源质奖励：未找到 HemogenComp.Value/Max 属性");
                    return;
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"血源质奖励：反射初始化失败: {ex}");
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

                    LogUtil.Message($"血源质获得: {target.LabelShort} +{actualGain * 100f:F1}点 ({curVal * 100f:F1} → {newValue * 100f:F1})");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"血源质奖励异常 ({target?.LabelShort ?? "null"}): {ex}");
                }
            }
        }

    }
}
