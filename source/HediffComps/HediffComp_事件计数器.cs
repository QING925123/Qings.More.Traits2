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

                StringBuilder sb = new StringBuilder();
                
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
            switch (Props.counterType)
            {
                case CounterType.Damage:
                    return "QING_EventCounter_Type_Damage".Translate();
                case CounterType.Kill:
                    return "QING_EventCounter_Type_Kill".Translate();
                case CounterType.Eat:
                    return "QING_EventCounter_Type_Eat".Translate();
                case CounterType.Sick:
                    return "QING_EventCounter_Type_Sick".Translate();
                case CounterType.Heal:
                    return "QING_EventCounter_Type_Heal".Translate();
                case CounterType.Build:
                    return "QING_EventCounter_Type_Build".Translate();
                case CounterType.Social:
                    return "QING_EventCounter_Type_Social".Translate();
                case CounterType.Harvest:
                    return "QING_EventCounter_Type_Harvest".Translate();
                case CounterType.Research:
                    return "QING_EventCounter_Type_Research".Translate();
                case CounterType.Sleep:
                    return "QING_EventCounter_Type_Sleep".Translate();
                case CounterType.Work:
                    return "QING_EventCounter_Type_Work".Translate();
                case CounterType.Trade:
                    return "QING_EventCounter_Type_Trade".Translate();
                case CounterType.Craft:
                    return "QING_EventCounter_Type_Craft".Translate();
                case CounterType.Mine:
                    return "QING_EventCounter_Type_Mine".Translate();
                case CounterType.Repair:
                    return "QING_EventCounter_Type_Repair".Translate();
                case CounterType.Cook:
                    return "QING_EventCounter_Type_Cook".Translate();
                case CounterType.Butcher:
                    return "QING_EventCounter_Type_Butcher".Translate();
                default:
                    return "";
            }
        }

        /// <summary>
        /// 获取奖励描述
        /// </summary>
        private string GetRewardsDescription()
        {
            StringBuilder sb = new StringBuilder();
            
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
            
            return sb.ToString();
        }

        /// <summary>
        /// 注册Harmony补丁（由Qing_PatchManager调用）
        /// </summary>
        public static void RegisterPatch(Harmony harmony)
        {
            if (harmony == null)
            {
                Log.Error("[QING_EventCounter] Harmony实例为null，无法注册补丁");
                return;
            }

            try
            {
                // 注册所有补丁（使用统一的后缀方法）
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn), nameof(Pawn.PreApplyDamage)),
                    prefix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(PreApplyDamagePrefix))
                );
                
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
                        new Type[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) }),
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
                
                // 睡眠和工作完成 - 使用JobDriver基类的Cleanup方法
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
                    AccessTools.Method(typeof(Thing), nameof(Thing.Destroy), new Type[] { typeof(DestroyMode) }),
                    postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(Thing_Destroy_Postfix))
                );
                
                // 采矿伤害记录 - 补丁Thing.TakeDamage方法，记录可矿物受到的伤害
                harmony.Patch(
                    AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage), new Type[] { typeof(DamageInfo) }),
                    prefix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(Thing_TakeDamage_Prefix))
                );
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_EventCounter] 注册Harmony补丁失败: {ex}");
            }
        }

        /// <summary>
        /// PreApplyDamage方法的前缀补丁
        /// 在应用伤害前检查并递减伤害计数器
        /// </summary>
        private static void PreApplyDamagePrefix(Pawn __instance, ref DamageInfo dinfo)
        {
            if (__instance == null || __instance.health?.hediffSet == null)
                return;

            // 创建副本列表避免集合修改异常
            var hediffs = __instance.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Damage)
                {
                    counterComp.OnEventTriggered(dinfo.Amount);
                }
            }
        }

        /// <summary>
        /// Pawn.Kill方法的后缀补丁
        /// 在击杀敌人时递增击杀计数器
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

            // 创建副本列表
            var hediffs = killer.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Kill)
                {
                    counterComp.OnEventTriggered(1);
                }
            }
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

            // 获取Pawn（使用Traverse工具）
            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn == null || pawn.health?.hediffSet == null)
                return;

            // 只计算疾病类健康状态
            if (!hediff.def.isBad || hediff.def.hediffClass == typeof(Hediff_MissingPart))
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

                // 检查睡眠
                if (__instance is JobDriver_LayDown && counterComp.Props.counterType == CounterType.Sleep)
                {
                    counterComp.OnEventTriggered(1);
                }
                // 检查DoBill相关工作
                else if (__instance is JobDriver_DoBill doBillDriver)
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
        private static void TryInteractWith_Postfix(Pawn_InteractionsTracker __instance, bool __result, Pawn recipient, InteractionDef intDef)
        {
            // 如果社交互动失败，直接返回
            if (!__result)
                return;

            // 获取发起社交的Pawn
            Pawn initiator = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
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
        private static void Thing_Destroy_Postfix(Thing __instance, DestroyMode mode)
        {
            // 检查是否为可矿物
            if (__instance == null || !__instance.def.mineable)
                return;

            // 从静态字典获取最后攻击者
            if (!lastDamageInfo.TryGetValue(__instance, out var dinfo))
                return;

            // 获取攻击者
            Pawn miner = dinfo.Instigator as Pawn;
            if (miner == null || miner.health?.hediffSet == null)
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
        private static readonly Dictionary<Thing, DamageInfo> lastDamageInfo = new();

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
        private void OnEventTriggered(float value)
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
                               Props.triggerWeathers != null && Props.triggerWeathers.Count > 0;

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
                    Trait trait = new Trait(reward.traitDef, reward.degree);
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
                    if (compQuality != null)
                    {
                        compQuality.SetQuality(reward.quality.Value, ArtGenerationContext.Colony);
                    }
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
                        string skillMsg = "";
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
            if (!ModsConfig.BiotechActive)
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
            if (!ModsConfig.BiotechActive)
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
                    availableGenes = DefDatabase<GeneDef>.AllDefs
                        .Where(g => !geneSet.HasActiveGene(g) && 
                                   g.displayCategory != null && 
                                   g.biostatCpx < 10 && // 过滤掉复杂度过高的基因
                                   !g.defName.Contains("Archite")) // 过滤掉超凡基因
                        .ToList();
                }
                else
                {
                    // 从指定的基因池中选择
                    if (reward.genePool == null || reward.genePool.Count == 0)
                        continue;

                    // 过滤出Pawn没有的基因
                    availableGenes = reward.genePool.Where(g => !geneSet.HasActiveGene(g)).ToList();
                }

                if (availableGenes.Count == 0)
                    continue;

                // 随机选择指定数量的基因
                int count = Mathf.Min(reward.count, availableGenes.Count);
                for (int i = 0; i < count; i++)
                {
                    int randomIndex = Rand.Range(0, availableGenes.Count);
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
    }
}
