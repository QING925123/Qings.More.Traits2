using QING_Traits.PatchSystem.EventSystem;
using QING_Traits.Utilities;
using RimWorld;
using System;
using System.Linq;
using System.Text;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 事件计数器组件
    /// 计数各种事件（受击、击杀、吃饭、生病、睡眠等）的次数,达到阈值后通过通用奖励执行器触发配置的效果（rewards）
    /// 已统一至通用奖励系统：效果全部由 QING_TraitRewardExecutor 执行，本组件只负责计数与触发
    ///
    /// 补丁说明：本类不注册任何 Harmony 补丁。
    /// 所有事件补丁统一由 Core/PatchSystem/Event/PatchManager_Event_事件管理.cs 中的 EventCounterPatches 注册，
    /// 避免同一份补丁逻辑存在两处实现而导致行为不一致。
    /// </summary>
    public class HediffComp_QING_EventCounter : HediffComp
    {
        /// <summary>
        /// 睡眠状态检测间隔（游戏刻）
        /// 入睡是持续数小时的状态，1 秒检测一次足以精确捕捉"入睡"瞬间，性能开销可忽略
        /// </summary>
        private const int SleepCheckIntervalTicks = 30;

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
        /// 上次检测时Pawn是否处于睡眠状态
        /// 仅在 false → true（入睡）的瞬间计数一次，避免一整段睡眠被反复计数
        /// </summary>
        private bool wasAsleep;

        /// <summary>
        /// 组件初始化
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            remainingCount = Props.maxCount;
            startTime = Find.TickManager.TicksGame;
            // 初始化睡眠状态，避免在Pawn已经睡着时挂载组件被误判为"刚入睡"
            wasAsleep = IsPawnAsleep();
        }

        /// <summary>
        /// 组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            remainingCount = Props.maxCount;
            startTime = Find.TickManager.TicksGame;
            // 初始化睡眠状态，避免在Pawn已经睡着时挂载组件被误判为"刚入睡"
            wasAsleep = IsPawnAsleep();

            // 计数器挂载是 hediff 集合变化的两处正式时机之一，也是查找缓存的第一层保险：
            // 通知缓存失效，下次查询会重新扫描。详见 Qing_EventCounterCache 的类注释。
            Qing_EventCounterCache.Invalidate(Pawn);
        }

        /// <summary>
        /// 组件被移除后调用 —— 计数器卸载是 hediff 集合变化的另一处正式时机。
        ///
        /// 与 CompPostPostAdd 对称地通知查找缓存失效。
        /// 即便此刻 Pawn 引用已被原版某些移除路径置空、导致 Invalidate 空转，也不会出错：
        /// 缓存条目的第二层校验（HediffSet 引用 + hediff 数量比对）会在下次查询时发现变化并重建。
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();

            Qing_EventCounterCache.Invalidate(Pawn);
        }

        /// <summary>
        /// 从存档加载数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref remainingCount, "remainingCount", Props.maxCount);
            Scribe_Values.Look(ref startTime, "startTime", Find.TickManager.TicksGame);
            Scribe_Values.Look(ref wasAsleep, "wasAsleep", false);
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

            // ===== 睡眠计数（Sleep）=====
            // 为什么不在 JobDriver.Cleanup 补丁里做：
            // 1. 原版 JobDriver_LayDown 的 toil 是 ToilCompleteMode.Never 且没有结束条件，
            //    睡醒时是由 CheckForJobOverride 以 InterruptOptional 结束任务，永远不会是 JobCondition.Succeeded；
            // 2. 自然睡醒时 curDriver.asleep 已被 RestUtility.ShouldWakeUp 置为 false，在 Cleanup 里判定不可靠。
            // 因此改为在组件侧检测原版 JobDriver.asleep 字段的上升沿（false → true），即"入睡"事件。
            // 该字段在床铺、地面、死亡休眠等所有睡眠形态下都会被置位，判定统一且无需额外补丁。
            if (Props.counterType == CounterType.Sleep && Pawn != null && Pawn.IsHashIntervalTick(SleepCheckIntervalTicks))
            {
                bool asleepNow = IsPawnAsleep();
                if (asleepNow && !wasAsleep)
                {
                    // 检测到入睡（上升沿）：计入一次睡眠
                    OnEventTriggered(1);
                }

                wasAsleep = asleepNow;
            }
        }

        /// <summary>
        /// 判断当前Pawn是否处于睡眠状态
        /// 使用原版 JobDriver.asleep 字段：该字段由 Toils_LayDown 在真正入睡时置位，
        /// 因此"躺下但未睡着"（如卧床休养）不会被计入
        /// </summary>
        private bool IsPawnAsleep()
        {
            return Pawn?.jobs?.curDriver?.asleep ?? false;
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

                // 检查是否有奖励（统一判断 rewards）
                if (Props.rewards != null && Props.rewards.Count > 0)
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
        /// 获取奖励描述（统一使用通用奖励词条 QING_RewardLabels.xml，由 QING_TraitRewardExecutor 生成）
        /// </summary>
        private string GetRewardsDescription()
        {
            StringBuilder sb = new();

            if (Props.rewards == null)
                return sb.ToString();

            foreach (var reward in Props.rewards)
            {
                if (reward == null || !reward.IsValid)
                    continue;

                string label = QING_TraitRewardExecutor.GetRewardLabel(reward);
                if (!label.NullOrEmpty())
                {
                    sb.AppendLine("QING_EventCounter_RewardLine".Translate(label));
                }
            }

            return sb.ToString();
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
        /// 触发效果（统一走通用奖励执行器）
        /// </summary>
        private void TriggerEffects()
        {
            if (Pawn?.health?.hediffSet == null || parent == null)
                return;

            // ===== 统一入口：所有奖励交给通用奖励执行器（traitHolder=organizer=Pawn，目标Self默认解析为自身） =====
            try
            {
                if (Props.rewards != null && Props.rewards.Count > 0)
                {
                    QING_TraitRewardExecutor.ExecuteRewardListSimple(Props.rewards, Pawn);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventCounter] 触发效果时出错: {ex}");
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
        /// 在健康状态标签中显示当前进度（如"击杀: 45/75"）
        /// 仅当配置了武器升级奖励时显示详细进度（保持血淬锻造原行为）
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                bool hasWeaponUpgrade = Props.rewards != null &&
                                        Props.rewards.Any(r => r != null && r.rewardType == TraitRewardType.WeaponUpgrade);
                if (hasWeaponUpgrade)
                {
                    string counterLabel = GetCounterLabel();
                    return $"{counterLabel}: {remainingCount}/{Props.maxCount}";
                }

                return base.CompLabelInBracketsExtra;
            }
        }
    }
}
