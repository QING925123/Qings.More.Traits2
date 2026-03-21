using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Verse;
using HarmonyLib;
using System.Reflection;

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
        /// 是否已注册Harmony补丁
        /// </summary>
        private static bool patchRegistered = false;

        /// <summary>
        /// 组件初始化
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            remainingCount = Props.maxCount;
            RegisterPatch();
        }

        /// <summary>
        /// 组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            remainingCount = Props.maxCount;
            RegisterPatch();
        }

        /// <summary>
        /// 从存档加载数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref remainingCount, "remainingCount", Props.maxCount);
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
                                  (Props.itemRewards != null && Props.itemRewards.Count > 0);
                
                if (hasRewards)
                {
                    sb.AppendLine();
                    sb.AppendLine("QING_EventCounter_Rewards".Translate());
                    
                    // 显示即将获得的奖励
                    string rewards = GetRewardsDescription();
                    sb.Append(rewards);
                }
                else if (Props.removeOnTrigger)
                {
                    sb.AppendLine();
                    sb.Append("QING_EventCounter_Disappear".Translate());
                }
                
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
                        sb.AppendLine("  - " + "QING_EventCounter_RewardHediff".Translate(reward.hediffDef.label));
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
                        sb.AppendLine("  - " + "QING_EventCounter_RewardTrait".Translate(reward.traitDef.label));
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
                        sb.AppendLine("  - " + "QING_EventCounter_RewardItem".Translate(reward.itemDef.label, reward.count));
                    }
                }
            }
            
            return sb.ToString();
        }

        /// <summary>
        /// 注册Harmony补丁
        /// </summary>
        private void RegisterPatch()
        {
            if (patchRegistered)
                return;

            try
            {
                var harmony = new Harmony("QING_Traits.EventCounter");
                
                // 根据计数类型注册不同的补丁
                switch (Props.counterType)
                {
                    case CounterType.Damage:
                        harmony.Patch(
                            AccessTools.Method(typeof(Pawn), nameof(Pawn.PreApplyDamage)),
                            prefix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(PreApplyDamagePrefix))
                        );
                        break;
                    case CounterType.Kill:
                        harmony.Patch(
                            AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                            postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(Pawn_Kill_Postfix))
                        );
                        break;
                    case CounterType.Eat:
                        harmony.Patch(
                            AccessTools.Method(typeof(Thing), nameof(Thing.Ingested)),
                            postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(IngestedPostfix))
                        );
                        break;
                    case CounterType.Sick:
                        harmony.Patch(
                            AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), 
                                new Type[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) }),
                            postfix: new HarmonyMethod(typeof(HediffComp_QING_EventCounter), nameof(AddHediffPostfix))
                        );
                        break;
                }
                
                patchRegistered = true;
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

            var hediffs = __instance.health.hediffSet.hediffs;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                var hediff = hediffs[i];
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

            var hediffs = killer.health.hediffSet.hediffs;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                var hediff = hediffs[i];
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

            var hediffs = ingester.health.hediffSet.hediffs;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                var hediff = hediffs[i];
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

            var hediffs = pawn.health.hediffSet.hediffs;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                var existingHediff = hediffs[i];
                var counterComp = existingHediff.TryGetComp<HediffComp_QING_EventCounter>();
                
                if (counterComp != null && counterComp.Props.counterType == CounterType.Sick)
                {
                    counterComp.OnEventTriggered(1);
                }
            }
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
                               Props.itemRewards != null && Props.itemRewards.Count > 0;

            if (hasAnyReward)
            {
                GiveHediffRewards();
                GiveTraitRewards();
                GiveItemRewards();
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
    }
}
