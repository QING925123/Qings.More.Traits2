using QING_Traits.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Verse;
using HarmonyLib;
using System.Reflection;
using Verse.AI;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 事件计数器组件
    /// 计数各种事件（受击、击杀、吃饭、生病等）的次数,达到阈值后触发配置的效果
    /// </summary>
    public class HediffComp_QING_EventCounter : HediffComp
    {
        // 使用 FieldRef 替代 Traverse，消除反射开销，提升性能
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> healthTrackerPawnRef =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");
        private static readonly AccessTools.FieldRef<Pawn_InteractionsTracker, Pawn> interactionsTrackerPawnRef =
            AccessTools.FieldRefAccess<Pawn_InteractionsTracker, Pawn>("pawn");
        /// <summary>
        /// 获取组件属性
        /// </summary>
        public HediffCompProperties_QING_EventCounter Props => (HediffCompProperties_QING_EventCounter)props;

        /// <summary>
        /// 剩余计数
        /// </summary>
        private int remainingCount;

        /// <summary>
        /// 开始时间
        /// </summary>
        private int startTime;

        /// <summary>
        /// 组件初始化
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            remainingCount = Props.maxCount;
            startTime = Find.TickManager.TicksGame;
        }

        /// <summary>
        /// 组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            remainingCount = Props.maxCount;
            startTime = Find.TickManager.TicksGame;
        }

        /// <summary>
        /// 从存档加载数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref remainingCount, "remainingCount", Props.maxCount);
            Scribe_Values.Look(ref startTime, "startTime", Find.TickManager.TicksGame);
        }

        /// <summary>
        /// 每帧更新
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            
            // 检查时间限制
            if (Props.timeLimitTicks > 0)
            {
                int currentTicks = Find.TickManager.TicksGame;
                if (currentTicks - startTime > Props.timeLimitTicks)
                {
                    // 时间到，重置计数器
                    remainingCount = Props.maxCount;
                    startTime = currentTicks;
                }
            }
        }

        /// <summary>
        /// 在健康状态面板上显示额外信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                if (Props == null)
                    return "";

                StringBuilder sb = new();
                
                // 显示剩余计数
                string counterLabel = GetCounterLabel();
                sb.AppendLine("QING_EventCounter_Remaining".Translate(counterLabel, remainingCount, Props.maxCount));
                
                // 检查是否有奖励
                bool hasRewards = (Props.hediffRewards != null && Props.hediffRewards.Count > 0) ||
                                  (Props.traitRewards != null && Props.traitRewards.Count > 0) ||
                                  (Props.itemRewards != null && Props.itemRewards.Count > 0) ||
                                  (Props.skillRewards != null && Props.skillRewards.Count > 0) ||
                                  (Props.geneRewards != null && Props.geneRewards.Count > 0) ||
                                  (Props.randomGeneRewards != null && Props.randomGeneRewards.Count > 0) ||
                                  (Props.removeTraitRewards != null && Props.removeTraitRewards.Count > 0) ||
                                  (Props.triggerEvents != null && Props.triggerEvents.Count > 0) ||
                                  (Props.triggerWeathers != null && Props.triggerWeathers.Count > 0);
                
                if (hasRewards)
                {
                    sb.AppendLine();
                    sb.AppendLine("QING_EventCounter_Rewards".Translate());
                    
                    // 显示即将获得的奖励
                    string rewards = GetRewardsDescription();
                    sb.Append(rewards);
                }
                
                // 始终显示循环信息
                sb.AppendLine();
                sb.Append(Props.removeOnTrigger ? "QING_EventCounter_LoopNo".Translate() : "QING_EventCounter_LoopYes".Translate());
                
                return sb.ToString().TrimEndNewlines();
            }
        }

        /// <summary>
        /// 获取计数器标签
        /// </summary>
        private string GetCounterLabel()
        {
            return Props.counterType switch
            {
                CounterType.Damage => (string)"QING_EventCounter_Type_Damage".Translate(),
                CounterType.Kill => (string)"QING_EventCounter_Type_Kill".Translate(),
                CounterType.Eat => (string)"QING_EventCounter_Type_Eat".Translate(),
                CounterType.Sick => (string)"QING_EventCounter_Type_Sick".Translate(),
                CounterType.Heal => (string)"QING_EventCounter_Type_Heal".Translate(),
                CounterType.Build => (string)"QING_EventCounter_Type_Build".Translate(),
                CounterType.Social => (string)"QING_EventCounter_Type_Social".Translate(),
                CounterType.Harvest => (string)"QING_EventCounter_Type_Harvest".Translate(),
                CounterType.Research => (string)"QING_EventCounter_Type_Research".Translate(),
                CounterType.Sleep => (string)"QING_EventCounter_Type_Sleep".Translate(),
                CounterType.Work => (string)"QING_EventCounter_Type_Work".Translate(),
                CounterType.Trade => (string)"QING_EventCounter_Type_Trade".Translate(),
                CounterType.Craft => (string)"QING_EventCounter_Type_Craft".Translate(),
                CounterType.Mine => (string)"QING_EventCounter_Type_Mine".Translate(),
                CounterType.Repair => (string)"QING_EventCounter_Type_Repair".Translate(),
                CounterType.Cook => (string)"QING_EventCounter_Type_Cook".Translate(),
                CounterType.Butcher => (string)"QING_EventCounter_Type_Butcher".Translate(),
                _ => "",
            };
        }

        /// <summary>
        /// 获取奖励描述
        /// </summary>
        private string GetRewardsDescription()
        {
            StringBuilder sb = new();
            
            // 健康状态奖励
            if (Props.hediffRewards != null && Props.hediffRewards.Count > 0)
            {
                foreach (var reward in Props.hediffRewards)
                {
                    if (reward.hediffDef != null)
                    {
                        sb.AppendLine("QING_EventCounter_RewardHediff".Translate(reward.hediffDef.label));
                    }
                }
            }
            
            // 特性奖励
            if (Props.traitRewards != null && Props.traitRewards.Count > 0)
            {
                foreach (var reward in Props.traitRewards)
                {
                    if (reward.traitDef != null)
                    {
                        sb.AppendLine("QING_EventCounter_RewardTrait".Translate(reward.traitDef.label));
                    }
                }
            }
            
            // 物品奖励
            if (Props.itemRewards != null && Props.itemRewards.Count > 0)
            {
                foreach (var reward in Props.itemRewards)
                {
                    if (reward.itemDef != null)
                    {
                        sb.AppendLine("QING_EventCounter_RewardItem".Translate(reward.itemDef.label, reward.count));
                    }
                }
            }
            
            // 技能奖励
            if (Props.skillRewards != null && Props.skillRewards.Count > 0)
            {
                foreach (var reward in Props.skillRewards)
                {
                    if (reward.skillDef != null)
                    {
                        // 构建技能奖励描述
                        string skillDesc = reward.skillDef.label;
                        if (reward.level > 0 && reward.experience > 0)
                        {
                            skillDesc += $" (+{reward.level}级, +{reward.experience}经验)";
                        }
                        else if (reward.level > 0)
                        {
                            skillDesc += $" (+{reward.level}级)";
                        }
                        else if (reward.experience > 0)
                        {
                            skillDesc += $" (+{reward.experience}经验)";
                        }
                        sb.AppendLine("QING_EventCounter_RewardSkill".Translate(skillDesc));
                    }
                }
            }
            
            // 基因奖励
            if (Props.geneRewards != null && Props.geneRewards.Count > 0)
            {
                foreach (var reward in Props.geneRewards)
                {
                    if (reward.geneDef != null)
                    {
                        sb.AppendLine("QING_EventCounter_RewardGene".Translate(reward.geneDef.label));
                    }
                }
            }

            // 随机基因奖励
            if (Props.randomGeneRewards != null && Props.randomGeneRewards.Count > 0)
            {
                foreach (var reward in Props.randomGeneRewards)
                {
                    if (reward.randomFromAll)
                    {
                        // 从所有基因中随机选择
                        sb.AppendLine("QING_EventCounter_RewardRandomGeneFromAll".Translate(reward.count));
                    }
                    else if (reward.genePool != null && reward.genePool.Count > 0)
                    {
                        // 从基因池中选择
                        sb.AppendLine("QING_EventCounter_RewardRandomGene".Translate(reward.count, reward.genePool.Count));
                    }
                }
            }

            // 移除特性奖励
            if (Props.removeTraitRewards != null && Props.removeTraitRewards.Count > 0)
            {
                foreach (var reward in Props.removeTraitRewards)
                {
                    if (reward.traitDef != null)
                    {
                        sb.AppendLine("QING_EventCounter_RemoveTrait".Translate(reward.traitDef.label));
                    }
                }
            }

            // 触发事件奖励
            if (Props.triggerEvents != null && Props.triggerEvents.Count > 0)
            {
                foreach (var reward in Props.triggerEvents)
                {
                    if (reward.incidentDef != null)
                    {
                        sb.AppendLine("QING_EventCounter_TriggerEvent".Translate(reward.incidentDef.label));
                    }
                }
            }

            // 触发天气奖励
            if (Props.triggerWeathers != null && Props.triggerWeathers.Count > 0)
            {
                foreach (var reward in Props.triggerWeathers)
                {
                    if (reward.weatherDef != null)
                    {
                        sb.AppendLine("QING_EventCounter_TriggerWeather".Translate(reward.weatherDef.label));
                    }
                }
            }

            // 武器升级奖励
            if (Props.weaponUpgradeRewards != null && Props.weaponUpgradeRewards.Count > 0)
            {
                foreach (var reward in Props.weaponUpgradeRewards)
                {
                    string slotLabel = reward.targetSlot == WeaponSlot.Primary 
                        ? "QING_WeaponUpgrade_SlotPrimary".Translate() 
                        : "QING_WeaponUpgrade_SlotSecondary".Translate();
                    sb.AppendLine("QING_EventCounter_RewardWeaponUpgrade".Translate(slotLabel, reward.qualityLevels));
                }
            }
            
            return sb.ToString();
        }

        /// <summary>
        /// 注册Harmony补丁（由Qing_PatchManager调用）
        /// </summary>
        public static void RegisterPatch(Harmony harmony)
        {
            if (harmony == null)
            {
                LogUtil.Error("[QING_EventCounter] Harmony实例为null，无法注册补丁");
                return;
            }

            try
            {
                // 注意：伤害(Damage)类型的事件已迁移到条件检测系统 PawnRecentlyDamagedChecker
                // 由 PatchManager_Event_事件管理 统一桥接，此处不再单独注册
                
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(Pawn_Kill_Postfix))
                );
                
                harmony.Patch(
                    AccessTools.Method(typeof(Thing), nameof(Thing.Ingested)),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(IngestedPostfix))
                );
                
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), 
                        [typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)]),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(AddHediffPostfix))
                );
                
                // 治疗工作完成
                harmony.Patch(
                    AccessTools.Method(typeof(JobDriver_TendPatient), "MakeNewToils"),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(JobDriver_TendPatient_MakeNewToils_Postfix))
                );
                
                // 建造完成
                harmony.Patch(
                    AccessTools.Method(typeof(Frame), nameof(Frame.CompleteConstruction)),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(Frame_CompleteConstruction_Postfix))
                );
                
                // 采集完成
                harmony.Patch(
                    AccessTools.Method(typeof(JobDriver_PlantWork), "MakeNewToils"),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(JobDriver_PlantWork_MakeNewToils_Postfix))
                );
                
                // 研究完成
                harmony.Patch(
                    AccessTools.Method(typeof(ResearchManager), nameof(ResearchManager.FinishProject)),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(ResearchManager_FinishProject_Postfix))
                );
                
                // 工作完成 - 使用JobDriver基类的Cleanup方法
                harmony.Patch(
                    AccessTools.Method(typeof(JobDriver), nameof(JobDriver.Cleanup)),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(JobDriver_Cleanup_Postfix))
                );
                
                // 交易完成
                harmony.Patch(
                    AccessTools.Method(typeof(Dialog_Trade), nameof(Dialog_Trade.Close)),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(Dialog_Trade_Close_Postfix))
                );
                
                // 社交互动完成 - 补丁Pawn_InteractionsTracker.TryInteractWith方法
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith)),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(TryInteractWith_Postfix))
                );
                
                // 采矿完成 - 补丁Thing.Destroy方法，检测可矿物被销毁
                harmony.Patch(
                    AccessTools.Method(typeof(Thing), nameof(Thing.Destroy), [typeof(DestroyMode)]),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(Thing_Destroy_Postfix))
                );
                
                // 采矿伤害记录 - 补丁Thing.TakeDamage方法，记录可矿物受到的伤害
                harmony.Patch(
                    AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage), [typeof(DamageInfo)]),
                    prefix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(Thing_TakeDamage_Prefix))
                );
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventCounter] 注册Harmony补丁失败: {ex}");
            }
        }

        /// <summary>
        /// Pawn.Kill方法的后缀补丁
        /// 在击杀敌人时递增击杀计数器
        /// 支持击杀目标过滤（白名单/黑名单/动物过滤）
        /// </summary>
        private static void Pawn_Kill_Postfix(Pawn __instance, DamageInfo? dinfo)
        {
            if (__instance == null)
                return;

            // 获取击杀者
            if (dinfo?.Instigator is not Pawn killer)
                return;

            // 检查击杀者是否有事件计数器组件
            if (killer.health?.hediffSet == null)
                return;

            // 获取受害者（用于过滤检查）
            Pawn victim = __instance;

            // 创建副本列表
            var hediffs = killer.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Kill)
                {
                    // 检查是否为有效的击杀目标
                    if (counterComp.IsValidKillTarget(victim))
                    {
                        counterComp.OnEventTriggered(1);
                    }
                }
            }
        }

        /// <summary>
        /// 检查击杀目标是否符合过滤条件（公开方法，供补丁管理中心调用）
        /// 支持类型开关、白名单、黑名单等多种方式
        ///
        /// 过滤优先级（从高到低）：
        /// 1. 黑名单（killTargetBlacklist）- 绝对拦截，无论其他配置如何
        /// 2. 白名单（killTargetWhitelist）- 只接受列表中的目标
        /// 3. 类型开关（countHumans/Animals/Mechanoids）- 分类控制
        ///
        /// 类型分类说明：
        /// - 人类：非动物、非机械的单位（殖民者、敌人、访客等）
        /// - 动物：所有具有Animal属性的单位（包括普通动物+机械动物）
        /// - 机械族：纯机械单位（Scyther、Centipede等，不具有Animal属性）
        /// </summary>
        /// <param name="victim">被击杀的Pawn</param>
        /// <returns>true=有效目标可计入，false=无效目标不计入</returns>
        public bool IsValidKillTarget(Pawn victim)
        {
            if (victim == null)
                return false;

            var props = Props;

            // ════════════════════════════════════════
            // 第1层：黑名单检查（最高优先级 - 绝对拦截）
            // ════════════════════════════════════════
            // 无论类型开关如何配置，黑名单中的目标一律不计入
            if (props.killTargetBlacklist != null && props.killTargetBlacklist.Count > 0)
            {
                foreach (var def in props.killTargetBlacklist)
                {
                    if (victim.def == def)
                    {
                        return false;
                    }
                }
            }

            // ════════════════════════════════════════
            // 第2层：白名单检查（第二优先级）
            // ════════════════════════════════════════
            // 如果配置了白名单，只有列表中的目标才会计入
            // 注意：白名单会覆盖类型开关的设置
            if (props.killTargetWhitelist != null && props.killTargetWhitelist.Count > 0)
            {
                bool found = false;
                foreach (var def in props.killTargetWhitelist)
                {
                    if (victim.def == def)
                    {
                        found = true;
                        break;
                    }
                }

                return found;
            }

            // ════════════════════════════════════════
            // 第3层：类型开关检查（默认过滤逻辑）
            // ════════════════════════════════════════
            // 只有在未配置黑白名单时，才会使用类型开关
            bool isAnimal = victim.RaceProps.Animal;
            bool isMechanoid = victim.RaceProps.IsMechanoid;

            // 动物检查（包括普通动物和机械动物）
            // 机械动物同时具有Animal和IsMechanoid属性，但统一归入"动物"类别
            if (isAnimal)
            {
                return props.countAnimals;
            }

            // 纯机械族检查（非动物的机械单位）
            if (isMechanoid)
            {
                return props.countMechanoids;
            }

            // 人类检查（非动物、非机械）
            return props.countHumans;
        }

        /// <summary>
        /// Ingested方法的后缀补丁
        /// 在进食时递增吃饭计数器
        /// </summary>
        private static void IngestedPostfix(Pawn ingester)
        {
            if (ingester == null || ingester.health?.hediffSet == null)
                return;

            // 创建副本列表
            var hediffs = ingester.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Eat)
                {
                    counterComp.OnEventTriggered(1);
                }
            }
        }

        /// <summary>
        /// AddHediff方法的后缀补丁
        /// 在生病时递增生病计数器
        /// </summary>
        private static void AddHediffPostfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            if (__instance == null || hediff == null)
                return;

            // 获取Pawn（使用 FieldRef，性能更好）
            Pawn pawn = healthTrackerPawnRef(__instance);
            if (pawn == null || pawn.health?.hediffSet == null)
                return;

            // 只计算真正的疾病类健康状态（会引发生病想法的）
            // 原实现使用 isBad 判断范围过宽（包括伤口、毒素、成瘾等）
            // 现改用 makesSickThought，与 RimWorld 原版 ThoughtWorker_Sick 保持一致
            if (!hediff.def.makesSickThought)
                return;

            // 创建副本列表
            var hediffs = pawn.health.hediffSet.hediffs.ToList();
            foreach (var existingHediff in hediffs)
            {
                var counterComp = existingHediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Sick)
                {
                    counterComp.OnEventTriggered(1);
                }
            }
        }

        /// <summary>
        /// JobDriver_TendPatient.MakeNewToils方法的后缀补丁
        /// 在完成医疗工作时递增治疗计数器
        /// </summary>
        private static void JobDriver_TendPatient_MakeNewToils_Postfix(JobDriver_TendPatient __instance, ref IEnumerable<Toil> __result)
        {
            if (__instance == null || __result == null)
                return;

            // 获取工作Pawn
            Pawn worker = __instance.pawn;
            if (worker == null || worker.health?.hediffSet == null)
                return;

            // 在最后一个Toil添加完成回调
            var toils = __result.ToList();
            if (toils.Count > 0)
            {
                var lastToil = toils[toils.Count - 1];
                lastToil.AddFinishAction(() =>
                {
                    if (worker.health?.hediffSet == null)
                        return;

                    // 创建副本列表
                    var hediffs = worker.health.hediffSet.hediffs.ToList();
                    foreach (var hediff in hediffs)
                    {
                        var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                        if (counterComp != null && counterComp.Props.counterType == CounterType.Heal)
                        {
                            counterComp.OnEventTriggered(1);
                        }
                    }
                });
            }

            __result = toils;
        }

        /// <summary>
        /// Frame.CompleteConstruction方法的后缀补丁
        /// 在建造完成时递增建造计数器
        /// </summary>
        private static void Frame_CompleteConstruction_Postfix(Frame __instance, Pawn worker)
        {
            if (__instance == null || worker == null || worker.health?.hediffSet == null)
                return;

            // 创建副本列表
            var hediffs = worker.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Build)
                {
                    counterComp.OnEventTriggered(1);
                }
            }
        }

        /// <summary>
        /// JobDriver_PlantWork.MakeNewToils方法的后缀补丁
        /// 在采集完成时递增采集计数器
        /// </summary>
        private static void JobDriver_PlantWork_MakeNewToils_Postfix(JobDriver_PlantWork __instance, ref IEnumerable<Toil> __result)
        {
            if (__instance == null || __result == null)
                return;

            // 获取工作Pawn
            Pawn worker = __instance.pawn;
            if (worker == null || worker.health?.hediffSet == null)
                return;

            // 在最后一个Toil添加完成回调
            var toils = __result.ToList();
            if (toils.Count > 0)
            {
                var lastToil = toils[toils.Count - 1];
                lastToil.AddFinishAction(() =>
                {
                    if (worker.health?.hediffSet == null)
                        return;

                    // 创建副本列表
                    var hediffs = worker.health.hediffSet.hediffs.ToList();
                    foreach (var hediff in hediffs)
                    {
                        var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                        if (counterComp != null && counterComp.Props.counterType == CounterType.Harvest)
                        {
                            counterComp.OnEventTriggered(1);
                        }
                    }
                });
            }

            __result = toils;
        }

        /// <summary>
        /// ResearchManager.FinishProject方法的后缀补丁
        /// 在完成研究时递增研究计数器
        /// </summary>
        private static void ResearchManager_FinishProject_Postfix(ResearchManager __instance, ResearchProjectDef proj)
        {
            if (__instance == null || proj == null)
                return;

            // 获取当前地图的所有殖民者
            var map = Find.CurrentMap;
            if (map == null)
                return;

            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn.health?.hediffSet == null)
                    continue;

                // 创建副本列表
                var hediffs = pawn.health.hediffSet.hediffs.ToList();
                foreach (var hediff in hediffs)
                {
                    var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                    if (counterComp != null && counterComp.Props.counterType == CounterType.Research)
                    {
                        counterComp.OnEventTriggered(1);
                    }
                }
            }
        }

        /// <summary>
        /// JobDriver.Cleanup方法的后缀补丁
        /// 在工作完成时递增相应计数器
        /// </summary>
        private static void JobDriver_Cleanup_Postfix(JobDriver __instance, JobCondition condition)
        {
            if (__instance == null || condition != JobCondition.Succeeded)
                return;

            // 获取Pawn
            Pawn pawn = __instance.pawn;
            if (pawn == null || pawn.health?.hediffSet == null)
                return;

            // 创建副本列表
            var hediffs = pawn.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp == null)
                    continue;

                // 检查DoBill相关工作
                if (__instance is JobDriver_DoBill doBillDriver)
                {
                    // 获取配方
                    var bill = doBillDriver.BillGiver?.BillStack?.Bills?.FirstOrDefault();
                    if (bill != null && bill.recipe != null)
                    {
                        var workSkill = bill.recipe.workSkill;
                        string recipeDefName = bill.recipe.defName.ToLower();

                        // 检查制作
                        if (counterComp.Props.counterType == CounterType.Craft && workSkill != null && workSkill.defName == "Crafting")
                        {
                            counterComp.OnEventTriggered(1);
                        }
                        // 检查烹饪
                        else if (counterComp.Props.counterType == CounterType.Cook && workSkill != null && workSkill.defName == "Cooking")
                        {
                            counterComp.OnEventTriggered(1);
                        }
                        // 检查修理
                        else if (counterComp.Props.counterType == CounterType.Repair && recipeDefName.Contains("repair"))
                        {
                            counterComp.OnEventTriggered(1);
                        }
                        // 检查屠宰
                        else if (counterComp.Props.counterType == CounterType.Butcher && (recipeDefName.Contains("butcher") || recipeDefName.Contains("slaughter")))
                        {
                            counterComp.OnEventTriggered(1);
                        }
                        // 检查采矿
                        else if (counterComp.Props.counterType == CounterType.Mine && (workSkill != null && workSkill.defName == "Mining" || recipeDefName.Contains("mine")))
                        {
                            counterComp.OnEventTriggered(1);
                        }
                        // 检查工作
                        else if (counterComp.Props.counterType == CounterType.Work)
                        {
                            counterComp.OnEventTriggered(1);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Dialog_Trade.Close方法的后缀补丁
        /// 在完成交易时递增交易计数器
        /// </summary>
        private static void Dialog_Trade_Close_Postfix(Dialog_Trade __instance)
        {
            if (__instance == null)
                return;

            // 获取交易谈判者
            Pawn playerNegotiator = TradeSession.playerNegotiator;
            if (playerNegotiator == null || playerNegotiator.health?.hediffSet == null)
                return;

            // 创建副本列表
            var hediffs = playerNegotiator.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Trade)
                {
                    counterComp.OnEventTriggered(1);
                }
            }
        }

        /// <summary>
        /// Pawn_InteractionsTracker.TryInteractWith方法的后缀补丁
        /// 在社交互动成功时递增社交计数器
        /// 参考热络特性的实现
        /// </summary>
        private static void TryInteractWith_Postfix(Pawn_InteractionsTracker __instance, bool __result)
        {
            // 如果社交互动失败，直接返回
            if (!__result)
                return;

            // 获取发起社交的Pawn（使用 FieldRef，性能更好）
            Pawn initiator = interactionsTrackerPawnRef(__instance);
            if (initiator == null || initiator.health?.hediffSet == null)
                return;

            // 创建副本列表
            var hediffs = initiator.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Social)
                {
                    counterComp.OnEventTriggered(1);
                }
            }
        }

        /// <summary>
        /// Thing.Destroy方法的后缀补丁
        /// 在可矿物被销毁时递增采矿计数器
        /// </summary>
        private static void Thing_Destroy_Postfix(Thing __instance)
        {
            // 检查是否为可矿物
            if (__instance == null || !__instance.def.mineable)
                return;

            // 从静态字典获取最后攻击者
            if (!lastDamageInfo.TryGetValue(__instance, out var dinfo))
                return;

            // 获取攻击者
            if (dinfo.Instigator is not Pawn miner || miner.health?.hediffSet == null)
                return;

            // 创建副本列表
            var hediffs = miner.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Mine)
                {
                    counterComp.OnEventTriggered(1);
                }
            }

            // 清理字典
            lastDamageInfo.Remove(__instance);
        }

        /// <summary>
        /// 静态字典：记录可矿物最后受到的伤害信息
        /// </summary>
        private static readonly Dictionary<Thing, DamageInfo> lastDamageInfo = [];

        /// <summary>
        /// Thing.TakeDamage方法的前缀补丁
        /// 记录可矿物受到的伤害信息（用于采矿计数）
        /// </summary>
        private static void Thing_TakeDamage_Prefix(Thing __instance, DamageInfo dinfo)
        {
            // 只记录可矿物受到的伤害
            if (__instance == null || !__instance.def.mineable)
                return;

            // 只记录由Pawn造成的伤害
            if (dinfo.Instigator is not Verse.Pawn)
                return;

            // 记录或更新伤害信息
            lastDamageInfo[__instance] = dinfo;
        }

        /// <summary>
        /// 当事件触发时调用
        /// </summary>
        public void OnEventTriggered(float value)
        {
            if (Pawn == null || Pawn.Dead)
                return;

            // 对于受击类型，忽略0伤害
            if (Props.counterType == CounterType.Damage && value <= 0)
                return;

            remainingCount--;

            if (Props.showMessage && !Props.countMessageKey.NullOrEmpty())
            {
                string counterLabel = GetCounterLabel();
                string message = Props.countMessageKey.Translate(Pawn.Named("PAWN"), counterLabel.Named("TYPE"), remainingCount.Named("REMAINING"));
                Messages.Message(message, Pawn, MessageTypeDefOf.NeutralEvent);
            }

            if (remainingCount <= 0)
            {
                TriggerEffects();
            }
        }

        /// <summary>
        /// 触发效果
        /// </summary>
        private void TriggerEffects()
        {
            if (Pawn?.health?.hediffSet == null || parent == null)
                return;

            bool hasAnyReward = Props.hediffRewards != null && Props.hediffRewards.Count > 0 ||
                               Props.traitRewards != null && Props.traitRewards.Count > 0 ||
                               Props.itemRewards != null && Props.itemRewards.Count > 0 ||
                               Props.skillRewards != null && Props.skillRewards.Count > 0 ||
                               Props.geneRewards != null && Props.geneRewards.Count > 0 ||
                               Props.randomGeneRewards != null && Props.randomGeneRewards.Count > 0 ||
                               Props.removeTraitRewards != null && Props.removeTraitRewards.Count > 0 ||
                               Props.triggerEvents != null && Props.triggerEvents.Count > 0 ||
                               Props.triggerWeathers != null && Props.triggerWeathers.Count > 0 ||
                               Props.weaponUpgradeRewards != null && Props.weaponUpgradeRewards.Count > 0;

            if (hasAnyReward)
            {
                GiveHediffRewards();
                GiveTraitRewards();
                GiveItemRewards();
                GiveSkillRewards();
                GiveGeneRewards();
                GiveRandomGeneRewards();
                RemoveTraitRewards();
                TriggerEvents();
                TriggerWeathers();
                GiveWeaponUpgradeRewards();
            }

            if (Props.showMessage && !Props.removedMessageKey.NullOrEmpty())
            {
                string counterLabel = GetCounterLabel();
                string message = Props.removedMessageKey.Translate(Pawn.Named("PAWN"), counterLabel.Named("TYPE"), parent.Label.Named("HEDIFF"));
                Messages.Message(message, Pawn, MessageTypeDefOf.NeutralEvent);
            }

            if (Props.removeOnTrigger)
            {
                Pawn.health.RemoveHediff(parent);
            }
            else
            {
                remainingCount = Props.maxCount;
            }
        }

        /// <summary>
        /// 给予健康状态奖励
        /// </summary>
        private void GiveHediffRewards()
        {
            if (Props.hediffRewards == null || Props.hediffRewards.Count == 0)
                return;

            foreach (var reward in Props.hediffRewards)
            {
                if (reward.hediffDef == null)
                    continue;

                BodyPartRecord part = null;
                if (reward.targetBodyPart != null)
                {
                    part = Pawn.RaceProps.body.AllParts.FirstOrDefault(x => x.def == reward.targetBodyPart);
                }

                if (reward.removeOldHediff)
                {
                    RemoveOldHediff(reward.hediffDef, part);
                }

                var hediff = HediffMaker.MakeHediff(reward.hediffDef, Pawn, part);
                hediff.Severity = reward.severity;

                if (reward.durationTicks > 0)
                {
                    hediff.TryGetComp<HediffComp_Disappears>()?.SetDuration(reward.durationTicks);
                }
                else if (reward.durationTicks == -1)
                {
                    var disappearsComp = hediff.TryGetComp<HediffComp_Disappears>();
                    if (disappearsComp != null)
                    {
                        disappearsComp.ticksToDisappear = int.MaxValue;
                    }
                }

                Pawn.health.AddHediff(hediff);
                
                // 显示获得健康状态的消息
                if (Props.showMessage)
                {
                    Messages.Message("QING_EventCounter_GainedHediff".Translate(Pawn.Named("PAWN"), reward.hediffDef.label.Named("HEDIFF")), Pawn, MessageTypeDefOf.PositiveEvent);
                }
            }
        }

        /// <summary>
        /// 移除旧的同名健康状态
        /// </summary>
        private void RemoveOldHediff(HediffDef hediffDef, BodyPartRecord part)
        {
            var oldHediffs = Pawn.health.hediffSet.hediffs
                .Where(h => h.def == hediffDef && (part == null || h.Part == part))
                .ToList();

            foreach (var oldHediff in oldHediffs)
            {
                Pawn.health.RemoveHediff(oldHediff);
            }
        }

        /// <summary>
        /// 给予特性奖励
        /// </summary>
        private void GiveTraitRewards()
        {
            if (Props.traitRewards == null || Props.traitRewards.Count == 0)
                return;

            foreach (var reward in Props.traitRewards)
            {
                if (reward.traitDef == null)
                    continue;

                if (!Pawn.story.traits.HasTrait(reward.traitDef))
                {
                    Trait trait = new(reward.traitDef, reward.degree);
                    Pawn.story.traits.GainTrait(trait);
                    
                    // 显示获得特性的消息
                    if (Props.showMessage)
                    {
                        Messages.Message("QING_EventCounter_GainedTrait".Translate(Pawn.Named("PAWN"), reward.traitDef.label.Named("TRAIT")), Pawn, MessageTypeDefOf.PositiveEvent);
                    }
                }
            }
        }

        /// <summary>
        /// 给予物品奖励
        /// </summary>
        private void GiveItemRewards()
        {
            if (Props.itemRewards == null || Props.itemRewards.Count == 0)
                return;

            foreach (var reward in Props.itemRewards)
            {
                if (reward.itemDef == null)
                    continue;

                Thing thing = ThingMaker.MakeThing(reward.itemDef);
                thing.stackCount = reward.count;

                if (reward.quality.HasValue)
                {
                    var compQuality = thing.TryGetComp<CompQuality>();
                    compQuality?.SetQuality(reward.quality.Value, ArtGenerationContext.Colony);
                }

                if (reward.hitPoints.HasValue)
                {
                    thing.HitPoints = reward.hitPoints.Value;
                }

                GenSpawn.Spawn(thing, Pawn.PositionHeld, Pawn.MapHeld);
                
                // 显示获得物品的消息
                if (Props.showMessage)
                {
                    Messages.Message("QING_EventCounter_GainedItem".Translate(Pawn.Named("PAWN"), reward.itemDef.label.Named("ITEM"), reward.count.Named("COUNT")), Pawn, MessageTypeDefOf.PositiveEvent);
                }
            }
        }

        /// <summary>
        /// 给予技能奖励
        /// </summary>
        private void GiveSkillRewards()
        {
            if (Props.skillRewards == null || Props.skillRewards.Count == 0)
                return;

            foreach (var reward in Props.skillRewards)
            {
                if (reward.skillDef == null)
                    continue;

                var skill = Pawn.skills?.GetSkill(reward.skillDef);
                if (skill != null)
                {
                    // 增加技能等级
                    if (reward.level > 0)
                    {
                        for (int i = 0; i < reward.level; i++)
                        {
                            skill.Level++;
                        }
                    }

                    // 增加技能经验
                    if (reward.experience > 0)
                    {
                        skill.Learn(reward.experience, direct: true);
                    }

                    // 显示获得技能的消息
                    if (Props.showMessage)
                    {
                        string skillMsg;
                        if (reward.level > 0 && reward.experience > 0)
                        {
                            skillMsg = $"{reward.skillDef.label} (+{reward.level}级, +{reward.experience}经验)";
                        }
                        else if (reward.level > 0)
                        {
                            skillMsg = $"{reward.skillDef.label} (+{reward.level}级)";
                        }
                        else if (reward.experience > 0)
                        {
                            skillMsg = $"{reward.skillDef.label} (+{reward.experience}经验)";
                        }
                        else
                        {
                            skillMsg = reward.skillDef.label;
                        }
                        Messages.Message("QING_EventCounter_GainedSkill".Translate(Pawn.Named("PAWN"), skillMsg.Named("SKILL")), Pawn, MessageTypeDefOf.PositiveEvent);
                    }
                }
            }
        }

        /// <summary>
        /// 给予基因奖励
        /// </summary>
        private void GiveGeneRewards()
        {
            if (Props.geneRewards == null || Props.geneRewards.Count == 0)
                return;

            // 检查是否有生物技术DLC
            if (!ModDetectionUtility.IsBiotechActive)
                return;

            foreach (var reward in Props.geneRewards)
            {
                if (reward.geneDef == null)
                    continue;

                // 获取基因集
                var geneSet = Pawn.genes;
                if (geneSet == null)
                    continue;

                // 检查是否已经有这个基因
                if (geneSet.HasActiveGene(reward.geneDef))
                    continue;

                // 添加基因
                geneSet.AddGene(reward.geneDef, false);

                // 显示获得基因的消息
                if (Props.showMessage)
                {
                    Messages.Message("QING_EventCounter_GainedGene".Translate(Pawn.Named("PAWN"), reward.geneDef.label.Named("GENE")), Pawn, MessageTypeDefOf.PositiveEvent);
                }
            }
        }

        /// <summary>
        /// 给予随机基因奖励
        /// </summary>
        private void GiveRandomGeneRewards()
        {
            if (Props.randomGeneRewards == null || Props.randomGeneRewards.Count == 0)
                return;

            // 检查是否有生物技术DLC
            if (!ModDetectionUtility.IsBiotechActive)
                return;

            foreach (var reward in Props.randomGeneRewards)
            {
                // 获取基因集
                var geneSet = Pawn.genes;
                if (geneSet == null)
                    continue;

                List<GeneDef> availableGenes;

                // 根据配置选择基因来源
                if (reward.randomFromAll)
                {
                    // 从所有可用基因中随机选择
                    availableGenes = [.. DefDatabase<GeneDef>.AllDefs
                        .Where(g => !geneSet.HasActiveGene(g) && 
                                   g.displayCategory != null && 
                                   g.biostatCpx < 10 && // 过滤掉复杂度过高的基因
                                   !g.defName.Contains("Archite"))];
                }
                else
                {
                    // 从指定的基因池中选择
                    if (reward.genePool == null || reward.genePool.Count == 0)
                        continue;

                    // 过滤出Pawn没有的基因
                    availableGenes = [.. reward.genePool.Where(g => !geneSet.HasActiveGene(g))];
                }

                if (availableGenes.Count == 0)
                    continue;

                // 随机选择指定数量的基因（使用联机兼容的确定性随机数）
                int count = Mathf.Min(reward.count, availableGenes.Count);
                for (int i = 0; i < count; i++)
                {
                    int randomIndex = MPSafeRandom.Range(0, availableGenes.Count, Pawn, "GeneReward");
                    var selectedGene = availableGenes[randomIndex];
                    availableGenes.RemoveAt(randomIndex);

                    // 添加基因
                    geneSet.AddGene(selectedGene, false);

                    // 显示获得随机基因的消息
                    if (Props.showMessage)
                    {
                        Messages.Message("QING_EventCounter_GainedRandomGene".Translate(Pawn.Named("PAWN"), selectedGene.label.Named("GENE")), Pawn, MessageTypeDefOf.PositiveEvent);
                    }
                }
            }
        }

        /// <summary>
        /// 移除特性奖励
        /// </summary>
        private void RemoveTraitRewards()
        {
            if (Props.removeTraitRewards == null || Props.removeTraitRewards.Count == 0)
                return;

            foreach (var reward in Props.removeTraitRewards)
            {
                if (reward.traitDef == null)
                    continue;

                // 检查Pawn是否有这个特性
                var trait = Pawn.story.traits.allTraits.FirstOrDefault(t => t.def == reward.traitDef && t.Degree == reward.degree);
                if (trait != null)
                {
                    // 移除特性
                    Pawn.story.traits.RemoveTrait(trait);

                    // 显示移除特性的消息
                    if (Props.showMessage)
                    {
                        Messages.Message("QING_EventCounter_RemovedTrait".Translate(Pawn.Named("PAWN"), reward.traitDef.label.Named("TRAIT")), Pawn, MessageTypeDefOf.NeutralEvent);
                    }
                }
            }
        }

        /// <summary>
        /// 触发事件
        /// </summary>
        private void TriggerEvents()
        {
            if (Props.triggerEvents == null || Props.triggerEvents.Count == 0)
                return;

            foreach (var reward in Props.triggerEvents)
            {
                if (reward.incidentDef == null)
                    continue;

                // 获取当前地图
                var map = Pawn.MapHeld;
                if (map == null)
                    continue;

                // 创建事件参数
                IncidentParms parms = reward.parms;
                if (parms == null)
                {
                    parms = new IncidentParms
                    {
                        target = map,
                        forced = true
                    };
                }
                else
                {
                    // 确保目标地图正确
                    parms.target = map;
                    parms.forced = true;
                }

                // 尝试触发事件
                if (reward.incidentDef.Worker.CanFireNow(parms))
                {
                    reward.incidentDef.Worker.TryExecute(parms);

                    // 显示触发事件的消息
                    if (Props.showMessage)
                    {
                        Messages.Message("QING_EventCounter_TriggeredEvent".Translate(Pawn.Named("PAWN"), reward.incidentDef.label.Named("EVENT")), Pawn, MessageTypeDefOf.NeutralEvent);
                    }
                }
            }
        }

        /// <summary>
        /// 触发天气
        /// </summary>
        private void TriggerWeathers()
        {
            if (Props.triggerWeathers == null || Props.triggerWeathers.Count == 0)
                return;

            foreach (var reward in Props.triggerWeathers)
            {
                if (reward.weatherDef == null)
                    continue;

                // 获取当前地图
                var map = Pawn.MapHeld;
                if (map == null)
                    continue;

                // 触发天气
                map.weatherManager.TransitionTo(reward.weatherDef);

                // 显示触发天气的消息
                if (Props.showMessage)
                {
                    Messages.Message("QING_EventCounter_TriggeredWeather".Translate(Pawn.Named("PAWN"), reward.weatherDef.label.Named("WEATHER")), Pawn, MessageTypeDefOf.NeutralEvent);
                }
            }
        }

        /// <summary>
        /// 给予武器升级奖励
        /// 升级Pawn手中武器的品质
        /// 
        /// 消息系统说明：
        /// - 所有消息均支持通过XML配置自定义翻译key
        /// - 如果未配置自定义消息，则使用默认的翻译key
        /// - 这种设计允许不同场景（血淬锻造、工匠之魂等）使用不同的提示文案
        /// </summary>
        private void GiveWeaponUpgradeRewards()
        {
            if (Props.weaponUpgradeRewards == null || Props.weaponUpgradeRewards.Count == 0)
                return;

            foreach (var reward in Props.weaponUpgradeRewards)
            {
                // 获取目标武器
                ThingWithComps weapon = GetTargetWeapon(reward.targetSlot);
                
                // 获取槽位标签
                string slotLabel = reward.targetSlot == WeaponSlot.Primary 
                    ? "QING_WeaponUpgrade_SlotPrimary".Translate() 
                    : "QING_WeaponUpgrade_SlotSecondary".Translate();
                
                // 检查是否有武器
                if (weapon == null)
                {
                    if (Props.showMessage)
                    {
                        // 使用自定义消息文本（如果配置了的话）
                        string message = GetFormattedMessage(reward.noWeaponMessage,
                            new Dictionary<string, string> { { "PAWN", Pawn.LabelShort }, { "SLOT", slotLabel } });
                        if (message != null)
                            Messages.Message(message, Pawn, MessageTypeDefOf.RejectInput);
                    }
                    continue;
                }

                // 检查武器是否有品质组件
                CompQuality qualityComp = weapon.TryGetComp<CompQuality>();
                if (qualityComp == null)
                {
                    if (Props.showMessage)
                    {
                        // 使用自定义消息文本（如果配置了的话）
                        string message = GetFormattedMessage(reward.cannotImproveMessage,
                            new Dictionary<string, string> { { "0", weapon.LabelCap } });
                        if (message != null)
                            Messages.Message(message, Pawn, MessageTypeDefOf.RejectInput);
                    }
                    continue;
                }

                // 确定最大品质上限
                QualityCategory maxQ = reward.maxQuality ?? QualityCategory.Legendary;

                // 检查是否已达最大品质
                if (qualityComp.Quality >= maxQ)
                {
                    if (Props.showMessage)
                    {
                        // 使用自定义消息文本（如果配置了的话）
                        string message = GetFormattedMessage(reward.maxQualityMessage,
                            new Dictionary<string, string> { { "0", weapon.LabelCap }, { "1", qualityComp.Quality.GetLabel() } });
                        if (message != null)
                            Messages.Message(message, Pawn, MessageTypeDefOf.NeutralEvent);
                    }
                    continue;
                }

                // 计算目标品质
                QualityCategory currentQuality = qualityComp.Quality;
                int targetQualityInt = (int)currentQuality + reward.qualityLevels;
                
                // 确保不超过最大品质
                int maxQualityInt = (int)maxQ;
                if (targetQualityInt > maxQualityInt)
                {
                    targetQualityInt = maxQualityInt;
                }
                
                // 转换回枚举
                QualityCategory targetQuality = (QualityCategory)targetQualityInt;

                // 在执行升级前保存品质标签（避免SetQuality后获取到错误值）
                string oldQualityLabel = currentQuality.GetLabel();
                string newQualityLabel = targetQuality.GetLabel();

                // 执行品质升级
                qualityComp.SetQuality(targetQuality, ArtGenerationContext.Colony);

                // 显示升级成功消息（使用预存的标签）
                if (Props.showMessage)
                {
                    string message = GetFormattedMessage(reward.successMessage,
                        new Dictionary<string, string> 
                        { 
                            { "PAWN", Pawn.LabelShort }, 
                            { "WEAPON", weapon.LabelCap }, 
                            { "OLD_QUALITY", oldQualityLabel },
                            { "NEW_QUALITY", newQualityLabel },
                            { "SLOT", slotLabel }
                        });
                    if (message != null)
                        Messages.Message(message, Pawn, MessageTypeDefOf.PositiveEvent);
                }
            }
        }

        /// <summary>
        /// 获取格式化后的消息文本
        /// 优先使用自定义消息文本，如果为空则返回空字符串
        /// </summary>
        /// <param name="customMessage">自定义消息文本（可为null）</param>
        /// <param name="parameters">参数字典，用于替换{PARAM}占位符</param>
        /// <returns>格式化后的最终消息文本，如果customMessage为空则返回null</returns>
        private string GetFormattedMessage(string customMessage, Dictionary<string, string> parameters)
        {
            if (string.IsNullOrEmpty(customMessage))
                return null;
            
            // 使用自定义文本并进行参数替换
            string result = customMessage;
            foreach (var param in parameters)
            {
                result = result.Replace("{" + param.Key + "}", param.Value);
            }
            return result;
        }

        /// <summary>
        /// 获取目标槽位的武器
        /// </summary>
        private ThingWithComps GetTargetWeapon(WeaponSlot slot)
        {
            if (Pawn?.equipment == null)
                return null;

            return slot switch
            {
                WeaponSlot.Primary => Pawn.equipment.Primary,
                // 注意：RimWorld 1.6版本可能不支持副手武器
                // 如果未来版本支持，可以取消下面的注释
                // WeaponSlot.Secondary => Pawn.equipment.Secondary,
                _ => null
            };
        }

        /// <summary>
        /// 在健康状态标签中显示当前进度（如"击杀: 45/75"）
        /// 仅当配置了武器升级奖励时显示详细进度
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                // 只有当配置了武器升级奖励时才显示进度（模仿血淬锻造的行为）
                if (Props.weaponUpgradeRewards != null && Props.weaponUpgradeRewards.Count > 0)
                {
                    string counterLabel = GetCounterLabel();
                    return $"{counterLabel}: {remainingCount}/{Props.maxCount}";
                }
                
                return base.CompLabelInBracketsExtra;
            }
        }
    }
}
