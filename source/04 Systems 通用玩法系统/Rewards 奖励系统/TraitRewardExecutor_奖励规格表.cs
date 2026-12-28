using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用奖励执行器（规格表分部）。
    ///
    /// 拆分动机：原本「执行分派」与「标签生成」各有一份 33 分支的 switch (reward.rewardType)，
    /// 两份分支互相独立维护，新增一个奖励类型要同时改两处，漏改一处就是静默降级
    /// （执行侧没有 default，标签侧 default 只回退成枚举名）。
    /// 本分部把「类型 → 执行 / 是否依赖目标 / 标签」三件套收进同一张 <see cref="RewardSpecs"/> 表，
    /// 新增奖励类型时只加一行表项 + 两个方法即可，且不会再出现「有执行无标签」的半成品。
    ///
    /// 同时把 <see cref="ResolveTargets"/> 的 12 分支 switch 表驱动化（<see cref="TargetResolvers"/>），
    /// 目标解析本就是「往 result 里塞 Pawn」的纯副作用分支，天然适合字典。
    ///
    /// 未做字典化的 switch（有意保留）：effectType / HediffStackMode / customEffectId /
    /// CorpseRiseMode / CorpseRiseFaction / DivideFaction —— 这些分支体只有 1–3 行、参数各不相同、
    /// 且带有 default 语义（如 CorpseRiseFaction.Default 要读全局配置），表驱动反而更难读。
    /// </summary>
    internal static partial class QING_TraitRewardExecutor
    {
        // ==================== 执行上下文 ====================

        /// <summary>
        /// 奖励执行上下文：把 <see cref="ExecuteRewardList"/> 的一串形参打成一包，
        /// 避免 33 个 Handler 各自声明一长串参数（也避免将来加参数时改 33 处）。
        /// 用 readonly struct + in 传参，不产生堆分配。
        /// </summary>
        internal readonly struct RewardExecContext
        {
            /// <summary>当前奖励配置。</summary>
            public readonly TraitRewardConfig Reward;
            /// <summary>特性持有者。</summary>
            public readonly Pawn TraitHolder;
            /// <summary>组织者 / 发起者。</summary>
            public readonly Pawn Organizer;
            /// <summary>地图。</summary>
            public readonly Map Map;
            /// <summary>上下文实际伤害量（仅伤害触发器场景非 0）。</summary>
            public readonly float DamageAmount;
            /// <summary>输出参数：本次实际落地的物品，供通知定位。</summary>
            public readonly List<Thing> SpawnedItemsOut;
            /// <summary>仪式参与者（仅仪式奖励场景非 null，透传给目标解析做参与者筛选）。</summary>
            public readonly IEnumerable<Pawn> RitualParticipants;
            /// <summary>攻击者（仅伤害触发器场景非 null，供 Attacker / LastAttacker 目标使用）。</summary>
            public readonly Pawn Attacker;

            public RewardExecContext(
                TraitRewardConfig reward,
                Pawn traitHolder,
                Pawn organizer,
                Map map,
                float damageAmount,
                List<Thing> spawnedItemsOut,
                IEnumerable<Pawn> ritualParticipants,
                Pawn attacker)
            {
                Reward = reward;
                TraitHolder = traitHolder;
                Organizer = organizer;
                Map = map;
                DamageAmount = damageAmount;
                SpawnedItemsOut = spawnedItemsOut;
                RitualParticipants = ritualParticipants;
                Attacker = attacker;
            }

            /// <summary>
            /// 惰性目标解析：只有真正需要目标的 Handler 才调用，
            /// 避免 SpawnItem / Weather / NextStage 这类无目标奖励白跑一次地图遍历
            /// （NearbyEnemies 会扫描地图 Pawn）。
            /// 这里直接转发 <see cref="ResolveTargets"/>，不用 Func 委托：
            /// 委托要靠闭包捕获 reward / traitHolder 等局部变量，每条奖励都会多一次闭包与委托分配，
            /// 与「readonly struct + in 传参、零堆分配」的设计自相矛盾。
            /// 每个 Handler 只会调用一次，因此不做结果缓存。
            /// </summary>
            public List<Pawn> GetTargets() => Reward.target == TraitRewardTarget.None
                ? []
                : ResolveTargets(Reward.target, TraitHolder, Organizer, Map,
                    Reward.targetRadius, Reward.affectEnemiesOnly, Reward.affectAlliesOnly,
                    Reward.affectOrganicsOnly, Reward.affectIncludeSelf, RitualParticipants, Attacker);
        }

        /// <summary>奖励执行委托：统一收上下文，由 Handler 自己决定是否调用 GetTargets()。</summary>
        private delegate void RewardHandler(in RewardExecContext ctx);
        private delegate bool CheckedRewardHandler(in RewardExecContext ctx);

        /// <summary>
        /// 单个奖励类型的规格：执行 + 是否要求目标 + 标签。
        /// 三者在同一行声明，保证不会出现「只加了执行忘了标签」。
        /// </summary>
        private sealed class RewardSpec
        {
            /// <summary>普通奖励用 Execute，需据结果决定是否通知的奖励用 TryExecute。二选一。</summary>
            public RewardHandler Execute;
            public CheckedRewardHandler TryExecute;
            /// <summary>
            /// 为 true 时，target 配置为 None 会整条跳过（等价于旧 switch 里 12 处
            /// <c>if (reward.target == TraitRewardTarget.None) break;</c>）。
            /// 为 false 时即使 None 也执行 —— 适用于 SpawnItem / Weather / TraitRandom 这类
            /// 不以「选中某些 Pawn」为前提的奖励。
            /// </summary>
            public bool RequiresTarget;
            /// <summary>
            /// 标签生成；返回 null 表示不在状态栏展示（如 SoundPlay 纯反馈音效）。
            /// </summary>
            public Func<TraitRewardConfig, string> Label;
        }

        // ==================== 规格表 ====================

        /// <summary>
        /// 奖励类型 → 执行规格。枚举里每个值都必须在此登记，
        /// 缺项会在启动时由 <see cref="QING_RewardSpecValidator"/> 报错，
        /// 运行期命中未登记类型也会记一次 ErrorOnce（旧 switch 是静默 break）。
        /// </summary>
        private static readonly Dictionary<TraitRewardType, RewardSpec> RewardSpecs = new()
        {
            [TraitRewardType.Hediff] = new RewardSpec { Execute = HandleHediff, RequiresTarget = true, Label = LabelHediff },
            [TraitRewardType.Mood] = new RewardSpec { Execute = HandleMood, RequiresTarget = true, Label = LabelMood },
            [TraitRewardType.SpawnItem] = new RewardSpec { Execute = HandleSpawnItem, Label = LabelSpawnItem },
            [TraitRewardType.Incident] = new RewardSpec { TryExecute = HandleIncident, Label = LabelIncident },
            [TraitRewardType.DevelopmentPoints] = new RewardSpec { Execute = HandleDevelopmentPoints, Label = LabelDevelopmentPoints },
            [TraitRewardType.SkillBoost] = new RewardSpec { Execute = HandleSkillBoost, Label = LabelSkillBoost },
            [TraitRewardType.AnomalyResearch] = new RewardSpec { Execute = HandleAnomalyResearch, Label = LabelAnomalyResearch },
            [TraitRewardType.PlantMatureAll] = new RewardSpec { Execute = HandlePlantMatureAll, Label = LabelPlantMatureAll },
            [TraitRewardType.FactionGoodwill] = new RewardSpec { Execute = HandleFactionGoodwill, Label = LabelFactionGoodwill },
            [TraitRewardType.AbilityCooldownRefresh] = new RewardSpec { Execute = HandleAbilityCooldownRefresh, Label = LabelAbilityCooldownRefresh },
            [TraitRewardType.PsyfocusRestore] = new RewardSpec { Execute = HandlePsyfocusRestore, Label = LabelPsyfocusRestore },
            [TraitRewardType.Custom] = new RewardSpec { TryExecute = HandleCustom, Label = LabelCustom },
            [TraitRewardType.HediffRemove] = new RewardSpec { Execute = HandleHediffRemove, RequiresTarget = true, Label = LabelHediffRemove },
            [TraitRewardType.Explosion] = new RewardSpec { Execute = HandleExplosion, Label = LabelExplosion },
            [TraitRewardType.AbilityGive] = new RewardSpec { Execute = HandleAbilityGive, RequiresTarget = true, Label = LabelAbilityGive },
            [TraitRewardType.SoundPlay] = new RewardSpec { Execute = HandleSoundPlay, Label = LabelSoundPlay },
            [TraitRewardType.VisualEffect] = new RewardSpec { Execute = HandleVisualEffect, Label = LabelVisualEffect },
            [TraitRewardType.HediffInRadius] = new RewardSpec { Execute = HandleHediffInRadius, Label = LabelHediffInRadius },
            [TraitRewardType.MoodInRadius] = new RewardSpec { Execute = HandleMoodInRadius, Label = LabelMoodInRadius },
            [TraitRewardType.Heal] = new RewardSpec { Execute = HandleHeal, RequiresTarget = true, Label = LabelHeal },
            [TraitRewardType.HemogenGain] = new RewardSpec { Execute = HandleHemogenGain, RequiresTarget = true, Label = LabelHemogenGain },
            [TraitRewardType.TraitGive] = new RewardSpec { Execute = HandleTraitGive, RequiresTarget = true, Label = LabelTraitGive },
            [TraitRewardType.TraitReplace] = new RewardSpec { Execute = HandleTraitReplace, RequiresTarget = true, Label = LabelTraitReplace },
            [TraitRewardType.TraitRemove] = new RewardSpec { Execute = HandleTraitRemove, RequiresTarget = true, Label = LabelTraitRemove },
            // 随机特性 / 尸体复苏 / 死亡分裂：直接以 traitHolder 为唯一目标，不走 ResolveTargets。
            // 原因：主战场是「死亡时触发」，此刻 pawn 已 Dead，而目标解析层与 TraitGive 的执行守卫
            // 都会跳过 Dead 的 Pawn，一旦走解析就会被整条吞掉。
            [TraitRewardType.TraitRandom] = new RewardSpec { Execute = HandleTraitRandom, Label = LabelTraitRandom },
            [TraitRewardType.GeneGive] = new RewardSpec { Execute = HandleGeneGive, RequiresTarget = true, Label = LabelGeneGive },
            [TraitRewardType.GeneRandom] = new RewardSpec { Execute = HandleGeneRandom, RequiresTarget = true, Label = LabelGeneRandom },
            [TraitRewardType.Weather] = new RewardSpec { Execute = HandleWeather, Label = LabelWeather },
            [TraitRewardType.WeaponUpgrade] = new RewardSpec { Execute = HandleWeaponUpgrade, Label = LabelWeaponUpgrade },
            [TraitRewardType.NextStage] = new RewardSpec { Execute = HandleNextStage, Label = LabelNextStage },
            [TraitRewardType.Inspiration] = new RewardSpec { Execute = HandleInspiration, RequiresTarget = true, Label = LabelInspiration },
            [TraitRewardType.Honor] = new RewardSpec { Execute = HandleHonor, RequiresTarget = true, Label = LabelHonor },
            [TraitRewardType.CorpseRise] = new RewardSpec { Execute = HandleCorpseRise, Label = LabelCorpseRise },
            [TraitRewardType.Divide] = new RewardSpec { Execute = HandleDivide, Label = LabelDivide },
        };

        /// <summary>供启动自检使用：查询某类型是否已登记执行规格。</summary>
        internal static bool HasRewardSpec(TraitRewardType type) => RewardSpecs.ContainsKey(type);

        /// <summary>供 <see cref="ExecuteRewardList"/> 使用：查表并取出规格。</summary>
        private static bool TryGetRewardSpec(TraitRewardType type, out RewardSpec spec)
            => RewardSpecs.TryGetValue(type, out spec);

        // ==================== 执行 Handler ====================
        // 每个 Handler 与原 switch 分支一一对应，方法体只有那一行调用，不做任何额外逻辑。

        /// <summary>施加状态。</summary>
        private static void HandleHediff(in RewardExecContext ctx)
            => ExecuteHediffReward(ctx.Reward, ctx.GetTargets(), ctx.TraitHolder, ctx.DamageAmount);

        /// <summary>心情。</summary>
        private static void HandleMood(in RewardExecContext ctx)
            => ExecuteMoodReward(ctx.Reward, ctx.GetTargets());

        /// <summary>生成物品（并把实际落地物品回写给调用方）。</summary>
        private static void HandleSpawnItem(in RewardExecContext ctx)
        {
            // 收集实际落地的物品，交给调用方用于把通知定位到物品位置
            List<Thing> spawnedItems = ExecuteSpawnItemReward(ctx.Reward, ctx.TraitHolder, ctx.Organizer, ctx.Map);
            if (spawnedItems != null && ctx.SpawnedItemsOut != null)
                ctx.SpawnedItemsOut.AddRange(spawnedItems);
        }

        /// <summary>触发事件。</summary>
        private static bool HandleIncident(in RewardExecContext ctx)
            => ExecuteIncidentReward(ctx.Reward, ctx.Map);

        /// <summary>文化发展点数。</summary>
        private static void HandleDevelopmentPoints(in RewardExecContext ctx)
            => ExecuteDevelopmentPointsReward(ctx.Reward, ctx.TraitHolder);

        /// <summary>技能提升。</summary>
        private static void HandleSkillBoost(in RewardExecContext ctx)
            => ExecuteSkillBoostReward(ctx.Reward, ctx.GetTargets());

        /// <summary>异常研究点数。</summary>
        private static void HandleAnomalyResearch(in RewardExecContext ctx)
            => ExecuteAnomalyResearchReward(ctx.Reward, ctx.TraitHolder);

        /// <summary>植物催熟。</summary>
        private static void HandlePlantMatureAll(in RewardExecContext ctx)
            => ExecutePlantMatureAllReward(ctx.Reward, ctx.TraitHolder, ctx.Map);

        /// <summary>阵营好感。</summary>
        private static void HandleFactionGoodwill(in RewardExecContext ctx)
            => ExecuteFactionGoodwillReward(ctx.Reward);

        /// <summary>刷新技能冷却。</summary>
        private static void HandleAbilityCooldownRefresh(in RewardExecContext ctx)
            => ExecuteAbilityCooldownRefreshReward(ctx.TraitHolder);

        /// <summary>恢复精神力。</summary>
        private static void HandlePsyfocusRestore(in RewardExecContext ctx)
            => ExecutePsyfocusRestoreReward(ctx.TraitHolder);

        /// <summary>自定义效果。</summary>
        private static bool HandleCustom(in RewardExecContext ctx)
            => ExecuteCustomReward(ctx.Reward, ctx.TraitHolder);

        /// <summary>移除状态。</summary>
        private static void HandleHediffRemove(in RewardExecContext ctx)
            => ExecuteHediffRemoveReward(ctx.Reward, ctx.GetTargets());

        /// <summary>爆炸。</summary>
        private static void HandleExplosion(in RewardExecContext ctx)
            => ExecuteExplosionReward(ctx.Reward, ctx.TraitHolder, ctx.Map);

        /// <summary>授予能力。</summary>
        private static void HandleAbilityGive(in RewardExecContext ctx)
            => ExecuteAbilityGiveReward(ctx.Reward, ctx.GetTargets());

        /// <summary>播放音效。</summary>
        private static void HandleSoundPlay(in RewardExecContext ctx)
            => ExecuteSoundPlayReward(ctx.Reward, ctx.TraitHolder);

        /// <summary>视觉效果。</summary>
        private static void HandleVisualEffect(in RewardExecContext ctx)
            => ExecuteVisualEffectReward(ctx.Reward, ctx.TraitHolder, ctx.Map);

        /// <summary>范围施加状态。</summary>
        private static void HandleHediffInRadius(in RewardExecContext ctx)
            => ExecuteHediffInRadiusReward(ctx.Reward, ctx.TraitHolder, ctx.Map);

        /// <summary>范围施加心情。</summary>
        private static void HandleMoodInRadius(in RewardExecContext ctx)
            => ExecuteMoodInRadiusReward(ctx.Reward, ctx.TraitHolder, ctx.Map);

        /// <summary>治疗。</summary>
        private static void HandleHeal(in RewardExecContext ctx)
            => ExecuteHealReward(ctx.Reward, ctx.GetTargets());

        /// <summary>获得血源质。</summary>
        private static void HandleHemogenGain(in RewardExecContext ctx)
            => ExecuteHemogenGainReward(ctx.Reward, ctx.GetTargets());

        /// <summary>给予特性。</summary>
        private static void HandleTraitGive(in RewardExecContext ctx)
            => ExecuteTraitGiveReward(ctx.Reward, ctx.GetTargets());

        /// <summary>移除特性。</summary>
        private static void HandleTraitRemove(in RewardExecContext ctx)
            => ExecuteTraitRemoveReward(ctx.Reward, ctx.GetTargets());

        /// <summary>随机特性（直接作用于持有者，不走目标解析，理由见规格表注释）。</summary>
        private static void HandleTraitRandom(in RewardExecContext ctx)
            => ExecuteTraitRandomReward(ctx.Reward, ctx.TraitHolder);

        /// <summary>给予基因。</summary>
        private static void HandleGeneGive(in RewardExecContext ctx)
            => ExecuteGeneGiveReward(ctx.Reward, ctx.GetTargets());

        /// <summary>随机基因。</summary>
        private static void HandleGeneRandom(in RewardExecContext ctx)
            => ExecuteGeneRandomReward(ctx.Reward, ctx.GetTargets());

        /// <summary>切换天气。</summary>
        private static void HandleWeather(in RewardExecContext ctx)
            => ExecuteWeatherReward(ctx.Reward, ctx.TraitHolder, ctx.Map);

        /// <summary>武器升级。</summary>
        private static void HandleWeaponUpgrade(in RewardExecContext ctx)
            => ExecuteWeaponUpgradeReward(ctx.Reward, ctx.TraitHolder);

        /// <summary>进入下一阶段。</summary>
        private static void HandleNextStage(in RewardExecContext ctx)
            => ExecuteNextStageReward(ctx.Reward, ctx.TraitHolder);

        /// <summary>触发灵感。</summary>
        private static void HandleInspiration(in RewardExecContext ctx)
            => ExecuteInspirationReward(ctx.Reward, ctx.GetTargets());

        /// <summary>授予帝国荣誉。</summary>
        private static void HandleHonor(in RewardExecContext ctx)
            => ExecuteHonorReward(ctx.Reward, ctx.GetTargets());

        /// <summary>
        /// 尸体复苏。与 Divide 都以「尸体」为唯一资源，谁先消耗谁生效、后来者静默跳过：
        /// CorpseRise 经 ResurrectionUtility.TryResurrect 消耗尸体，Divide 末尾 corpse.Destroy()，
        /// 因此同一奖励列表里共存不会冲突，但推荐把 CorpseRise 写在 Divide 之前。
        /// </summary>
        private static void HandleCorpseRise(in RewardExecContext ctx)
            => ExecuteCorpseRiseReward(ctx.Reward, ctx.TraitHolder);

        /// <summary>死亡分裂（同上，直接吃持有者的尸体）。</summary>
        private static void HandleDivide(in RewardExecContext ctx)
            => ExecuteDivideReward(ctx.Reward, ctx.TraitHolder);

        // ==================== 标签生成 ====================
        // 每个方法对应原 switch 的一个 case，返回 null 表示该类型不在状态栏展示。

        /// <summary>施加状态。</summary>
        private static string LabelHediff(TraitRewardConfig reward)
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

        /// <summary>心情。</summary>
        private static string LabelMood(TraitRewardConfig reward)
        {
            string thoughtLabel = !reward.thoughtDef.NullOrEmpty()
                ? DefDatabase<ThoughtDef>.GetNamedSilentFail(reward.thoughtDef)?.label ?? reward.thoughtDef
                : "QING_Unknown".Translate();
            return (string)"QING_RewardLabel_Mood".Translate(thoughtLabel, reward.moodMultiplier);
        }

        /// <summary>生成物品。</summary>
        private static string LabelSpawnItem(TraitRewardConfig reward)
            => reward.thingDef != null
                ? (string)"QING_RewardLabel_SpawnItem".Translate(reward.thingDef.label, reward.stackCount)
                : (string)"QING_Unknown".Translate();

        /// <summary>触发事件。</summary>
        private static string LabelIncident(TraitRewardConfig reward)
        {
            string incidentLabel = !reward.incidentDef.NullOrEmpty()
                ? DefDatabase<IncidentDef>.GetNamedSilentFail(reward.incidentDef)?.label ?? reward.incidentDef
                : (string)"QING_Unknown".Translate();
            return (string)"QING_RewardLabel_Incident".Translate(incidentLabel);
        }

        /// <summary>自定义效果（按 customEffectId 细分）。</summary>
        private static string LabelCustom(TraitRewardConfig reward)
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

        /// <summary>文化发展点数。</summary>
        private static string LabelDevelopmentPoints(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_DevelopmentPoints".Translate(reward.developmentPoints);

        /// <summary>技能提升。</summary>
        private static string LabelSkillBoost(TraitRewardConfig reward)
        {
            string skillName = (string)"QING_RewardLabel_SkillAll".Translate();
            if (reward.targetSkills != null && reward.targetSkills.Count > 0)
            {
                SkillDef skillDef = DefDatabase<SkillDef>.GetNamedSilentFail(reward.targetSkills[0]);
                if (skillDef != null) skillName = skillDef.label;
            }
            return (string)"QING_RewardLabel_SkillBoost".Translate(skillName + " +" + reward.skillBoostAmount);
        }

        /// <summary>异常研究。</summary>
        private static string LabelAnomalyResearch(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_AnomalyResearch".Translate(reward.anomalyResearchAmount);

        /// <summary>植物催熟。</summary>
        private static string LabelPlantMatureAll(TraitRewardConfig reward)
            => reward.radius > 0f
                ? (string)"QING_RewardLabel_PlantMatureRadius".Translate(reward.radius.ToString("F0"))
                : (string)"QING_RewardLabel_PlantMature".Translate();

        /// <summary>阵营好感。</summary>
        private static string LabelFactionGoodwill(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_FactionGoodwill".Translate(
                reward.factionGoodwillChange > 0 ? "+" + reward.factionGoodwillChange : reward.factionGoodwillChange.ToString());

        /// <summary>刷新技能冷却。</summary>
        private static string LabelAbilityCooldownRefresh(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_AbilityCooldownRefresh".Translate();

        /// <summary>恢复精神力。</summary>
        private static string LabelPsyfocusRestore(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_PsyfocusRestore".Translate();

        /// <summary>移除状态。</summary>
        private static string LabelHediffRemove(TraitRewardConfig reward)
            => reward.hediffDefToRemove != null
                ? (string)"QING_RewardLabel_HediffRemove".Translate(reward.hediffDefToRemove.label)
                : (string)"QING_Unknown".Translate();

        /// <summary>爆炸。</summary>
        private static string LabelExplosion(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_Explosion".Translate(
                reward.explosionRadius.ToString("F0"), reward.explosionDamage);

        /// <summary>授予能力。</summary>
        private static string LabelAbilityGive(TraitRewardConfig reward)
            => reward.abilitiesToGive != null && reward.abilitiesToGive.Count > 0
                ? (string)"QING_RewardLabel_AbilityGive".Translate(reward.abilitiesToGive.Count)
                : (string)"QING_Unknown".Translate();

        /// <summary>播放音效：纯反馈，不展示。</summary>
        private static string LabelSoundPlay(TraitRewardConfig reward) => null;

        /// <summary>视觉效果。</summary>
        private static string LabelVisualEffect(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_VisualEffect".Translate(
                reward.visualEffectType ?? "Gas", reward.visualEffectRadius.ToString("F0"));

        /// <summary>范围施加状态。</summary>
        private static string LabelHediffInRadius(TraitRewardConfig reward)
            => reward.hediffDef != null
                ? (string)"QING_RewardLabel_HediffInRadius".Translate(reward.hediffDef.label, reward.targetRadius.ToString("F0"))
                : (string)"QING_Unknown".Translate();

        /// <summary>范围施加心情。</summary>
        private static string LabelMoodInRadius(TraitRewardConfig reward)
        {
            string thoughtLabel = !reward.thoughtDef.NullOrEmpty()
                ? DefDatabase<ThoughtDef>.GetNamedSilentFail(reward.thoughtDef)?.label ?? reward.thoughtDef
                : (string)"QING_Unknown".Translate();
            return (string)"QING_RewardLabel_MoodInRadius".Translate(thoughtLabel, reward.moodMultiplier);
        }

        /// <summary>治疗。</summary>
        private static string LabelHeal(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_Heal".Translate();

        /// <summary>获得血源质。</summary>
        private static string LabelHemogenGain(TraitRewardConfig reward)
        {
            if (reward.hemogenAmount > 0f)
                return (string)"QING_RewardLabel_Hemogen".Translate(reward.hemogenAmount);
            if (reward.hemogenPercentOfMax > 0f)
                return (string)"QING_RewardLabel_HemogenPercent".Translate((reward.hemogenPercentOfMax * 100f).ToString("F0"));
            return (string)"QING_RewardLabel_Hemogen".Translate(reward.hemogenAmount);
        }

        /// <summary>给予特性。</summary>
        private static string LabelTraitGive(TraitRewardConfig reward)
        {
            // 特性名取自 degreeDatas，避免顶层 label 为空时描述出现空白
            string traitLabel = GetTraitDisplayLabel(reward.traitDef, reward.traitDegree);
            return !traitLabel.NullOrEmpty()
                ? (string)"QING_RewardLabel_TraitGive".Translate(traitLabel)
                : (string)"QING_Unknown".Translate();
        }

        private static string LabelTraitReplace(TraitRewardConfig reward)
            => "QING_RewardLabel_TraitReplace".Translate(
                GetTraitDisplayLabel(reward.sourceTraitDef, reward.sourceTraitDegree),
                GetTraitDisplayLabel(reward.traitDef, reward.traitDegree)).ToString();

        /// <summary>移除特性。</summary>
        private static string LabelTraitRemove(TraitRewardConfig reward)
        {
            string traitLabel = GetTraitDisplayLabel(reward.traitDef, reward.traitDegree);
            return !traitLabel.NullOrEmpty()
                ? (string)"QING_RewardLabel_TraitRemove".Translate(traitLabel)
                : (string)"QING_Unknown".Translate();
        }

        /// <summary>随机特性：抽取结果在配置阶段未知，只展示次数。</summary>
        private static string LabelTraitRandom(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_TraitRandom".Translate(reward.traitRandomCount);

        /// <summary>给予基因。</summary>
        private static string LabelGeneGive(TraitRewardConfig reward)
            => reward.geneDef != null
                ? (string)"QING_RewardLabel_GeneGive".Translate(reward.geneDef.label)
                : (string)"QING_Unknown".Translate();

        /// <summary>随机基因。</summary>
        private static string LabelGeneRandom(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_GeneRandom".Translate(reward.geneRandomCount);

        /// <summary>切换天气。</summary>
        private static string LabelWeather(TraitRewardConfig reward)
            => reward.weatherDef != null
                ? (string)"QING_RewardLabel_Weather".Translate(reward.weatherDef.label)
                : (string)"QING_Unknown".Translate();

        /// <summary>武器升级。</summary>
        private static string LabelWeaponUpgrade(TraitRewardConfig reward)
        {
            string slotLabel = reward.weaponSlot == WeaponUpgradeSlot.Secondary
                ? (string)"QING_RewardLabel_WeaponSlotSecondary".Translate()
                : (string)"QING_RewardLabel_WeaponSlotPrimary".Translate();
            return (string)"QING_RewardLabel_WeaponUpgrade".Translate(slotLabel, reward.weaponQualityLevels);
        }

        /// <summary>进入下一阶段。</summary>
        private static string LabelNextStage(TraitRewardConfig reward)
            => reward.nextStageHediffDef != null
                ? (string)"QING_RewardLabel_NextStage".Translate(reward.nextStageHediffDef.label)
                : (string)"QING_Unknown".Translate();

        /// <summary>触发灵感。</summary>
        private static string LabelInspiration(TraitRewardConfig reward)
            => reward.inspirationDef != null
                ? (string)"QING_RewardLabel_Inspiration".Translate(reward.inspirationDef.label)
                : (string)"QING_Unknown".Translate();

        /// <summary>授予帝国荣誉。</summary>
        private static string LabelHonor(TraitRewardConfig reward)
            => (string)"QING_RewardLabel_Honor".Translate(reward.honorPoints);

        /// <summary>尸体复苏。</summary>
        private static string LabelCorpseRise(TraitRewardConfig reward)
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

        /// <summary>死亡分裂。</summary>
        private static string LabelDivide(TraitRewardConfig reward)
        {
            string kindLabel = GetFirstResolvedPawnKindLabel(reward);
            string countLabel = reward.dividePawnCount.min == reward.dividePawnCount.max
                ? reward.dividePawnCount.min.ToString()
                : reward.dividePawnCount.min + "~" + reward.dividePawnCount.max;
            return (string)"QING_RewardLabel_Divide".Translate(kindLabel, countLabel);
        }

        // ==================== 目标解析规格表 ====================

        /// <summary>
        /// 目标解析上下文：ResolveTargets 的 11 个形参打包，
        /// 结果直接写进 <see cref="Result"/>（与原 switch 各分支「往 result 里 Add」等价）。
        /// </summary>
        private readonly struct TargetResolveContext
        {
            public readonly List<Pawn> Result;
            public readonly Pawn TraitHolder;
            public readonly Pawn Organizer;
            public readonly Pawn Attacker;
            public readonly Map Map;
            public readonly float SearchRadius;
            public readonly bool AffectEnemiesOnly;
            public readonly bool AffectAlliesOnly;
            public readonly bool AffectOrganicsOnly;
            public readonly bool AffectIncludeSelf;
            public readonly IEnumerable<Pawn> RitualParticipants;

            public TargetResolveContext(
                List<Pawn> result,
                Pawn traitHolder,
                Pawn organizer,
                Pawn attacker,
                Map map,
                float searchRadius,
                bool affectEnemiesOnly,
                bool affectAlliesOnly,
                bool affectOrganicsOnly,
                bool affectIncludeSelf,
                IEnumerable<Pawn> ritualParticipants)
            {
                Result = result;
                TraitHolder = traitHolder;
                Organizer = organizer;
                Attacker = attacker;
                Map = map;
                SearchRadius = searchRadius;
                AffectEnemiesOnly = affectEnemiesOnly;
                AffectAlliesOnly = affectAlliesOnly;
                AffectOrganicsOnly = affectOrganicsOnly;
                AffectIncludeSelf = affectIncludeSelf;
                RitualParticipants = ritualParticipants;
            }
        }

        /// <summary>目标解析委托。</summary>
        private delegate void TargetResolver(in TargetResolveContext ctx);

        /// <summary>
        /// 目标类型 → 解析器。None 不登记（结果为空列表，与原 switch 的空分支等价）。
        /// </summary>
        private static readonly Dictionary<TraitRewardTarget, TargetResolver> TargetResolvers = new()
        {
            [TraitRewardTarget.Self] = ResolveTargetSelf,
            [TraitRewardTarget.Organizer] = ResolveTargetOrganizer,
            [TraitRewardTarget.AllParticipants] = ResolveTargetAllParticipants,
            [TraitRewardTarget.AllColonists] = ResolveTargetAllColonists,
            [TraitRewardTarget.Slaves] = ResolveTargetSlaves,
            [TraitRewardTarget.Prisoners] = ResolveTargetPrisoners,
            [TraitRewardTarget.NearbyEnemies] = ResolveTargetNearbyEnemies,
            [TraitRewardTarget.NearbyAllies] = ResolveTargetNearbyAllies,
            [TraitRewardTarget.NearbyPawns] = ResolveTargetNearbyPawns,
            [TraitRewardTarget.Attacker] = ResolveTargetAttacker,
            [TraitRewardTarget.LastAttacker] = ResolveTargetLastAttacker,
        };

        /// <summary>自身。</summary>
        private static void ResolveTargetSelf(in TargetResolveContext ctx)
        {
            if (ctx.TraitHolder != null)
                ctx.Result.Add(ctx.TraitHolder);
        }

        /// <summary>组织者。</summary>
        private static void ResolveTargetOrganizer(in TargetResolveContext ctx)
        {
            if (ctx.Organizer != null)
                ctx.Result.Add(ctx.Organizer);
        }

        /// <summary>仪式参与者；无参与者列表时回退为持有者 + 组织者。</summary>
        private static void ResolveTargetAllParticipants(in TargetResolveContext ctx)
        {
            if (ctx.RitualParticipants != null && ctx.RitualParticipants.Any())
            {
                ctx.Result.AddRange(ctx.RitualParticipants.Where(p => p != null && !p.Dead));
                return;
            }
            // 回退逻辑：只包含特性持有者和组织者
            if (ctx.TraitHolder != null)
                ctx.Result.Add(ctx.TraitHolder);
            if (ctx.Organizer != null && ctx.Organizer != ctx.TraitHolder)
                ctx.Result.Add(ctx.Organizer);
        }

        /// <summary>殖民地自由人。</summary>
        private static void ResolveTargetAllColonists(in TargetResolveContext ctx)
        {
            if (ctx.Map != null && ctx.Map.mapPawns?.FreeColonists != null)
                ctx.Result.AddRange(ctx.Map.mapPawns.FreeColonists.Where(p => p != null && !p.Dead));
        }

        /// <summary>殖民地奴隶。</summary>
        private static void ResolveTargetSlaves(in TargetResolveContext ctx)
        {
            if (ctx.Map != null && ctx.Map.mapPawns?.AllPawnsSpawned != null)
                ctx.Result.AddRange(ctx.Map.mapPawns.AllPawnsSpawned.Where(p => p != null && !p.Dead && p.IsSlaveOfColony));
        }

        /// <summary>殖民地囚犯。</summary>
        private static void ResolveTargetPrisoners(in TargetResolveContext ctx)
        {
            if (ctx.Map != null && ctx.Map.mapPawns?.PrisonersOfColony != null)
                ctx.Result.AddRange(ctx.Map.mapPawns.PrisonersOfColony.Where(p => p != null && !p.Dead));
        }

        /// <summary>范围内的敌人。</summary>
        private static void ResolveTargetNearbyEnemies(in TargetResolveContext ctx)
            => ResolveNearbyPawns(ctx.Result, ctx.TraitHolder, ctx.Map, ctx.SearchRadius,
                requireEnemy: true, requireAlly: false,
                ctx.AffectOrganicsOnly, ctx.AffectIncludeSelf);

        /// <summary>范围内的友方。</summary>
        private static void ResolveTargetNearbyAllies(in TargetResolveContext ctx)
            => ResolveNearbyPawns(ctx.Result, ctx.TraitHolder, ctx.Map, ctx.SearchRadius,
                requireEnemy: false, requireAlly: true,
                ctx.AffectOrganicsOnly, ctx.AffectIncludeSelf);

        /// <summary>范围内的小人（阵营筛选由配置决定）。</summary>
        private static void ResolveTargetNearbyPawns(in TargetResolveContext ctx)
            => ResolveNearbyPawns(ctx.Result, ctx.TraitHolder, ctx.Map, ctx.SearchRadius,
                requireEnemy: ctx.AffectEnemiesOnly, requireAlly: ctx.AffectAlliesOnly,
                ctx.AffectOrganicsOnly, ctx.AffectIncludeSelf);

        /// <summary>攻击者：由调用方（如伤害触发器）注入。</summary>
        private static void ResolveTargetAttacker(in TargetResolveContext ctx)
        {
            // 应用有机体过滤：排除机械族等无机生命（酸血反伤不应让机械体中毒）
            if (ctx.Attacker != null && !ctx.Attacker.Dead && PassesOrganicsFilter(ctx.Attacker, ctx.AffectOrganicsOnly))
                ctx.Result.Add(ctx.Attacker);
        }

        /// <summary>最近一次攻击者：同攻击者上下文（伤害触发器场景下与本次一致）。</summary>
        private static void ResolveTargetLastAttacker(in TargetResolveContext ctx)
        {
            if (ctx.Attacker != null && !ctx.Attacker.Dead && PassesOrganicsFilter(ctx.Attacker, ctx.AffectOrganicsOnly))
                ctx.Result.Add(ctx.Attacker);
        }
    }

    /// <summary>
    /// 奖励规格表启动自检：枚举里每个 <see cref="TraitRewardType"/> 都必须有执行规格。
    /// 旧实现里漏写一个 case 是完全静默的（执行侧无 default、标签侧回退成枚举名），
    /// 这层自检让漏配在启动日志里立刻可见。
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class QING_RewardSpecValidator
    {
        static QING_RewardSpecValidator()
        {
            try
            {
                foreach (TraitRewardType type in Enum.GetValues(typeof(TraitRewardType)))
                {
                    if (!QING_TraitRewardExecutor.HasRewardSpec(type))
                        LogUtil.Error($"[TraitReward] 奖励类型 {type} 未在 RewardSpecs 登记执行规格，执行时将被跳过");
                }
            }
            catch (Exception ex)
            {
                // 自检本身绝不能阻断启动
                LogUtil.Error($"奖励规格表自检异常: {ex}");
            }
        }
    }
}
