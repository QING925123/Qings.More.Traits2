using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 事件计数器组件的属性定义
    /// 用于配置健康状态在达到指定次数后触发通用奖励列表（rewards）
    /// 已统一至通用奖励系统 TraitRewardConfig，支持所有 TraitRewardType
    /// </summary>
    public class HediffCompProperties_QING_EventCounter : HediffCompProperties
    {
        public HediffCompProperties_QING_EventCounter()
        {
            this.compClass = typeof(HediffComp_QING_EventCounter);
        }

        /// <summary>
        /// 计数类型
        /// Damage = 受击次数
        /// Kill = 击杀次数
        /// Eat = 吃饭次数
        /// Sick = 生病次数
        /// ...（见 CounterType 枚举）
        /// </summary>
        public CounterType counterType = CounterType.Damage;

        /// <summary>
        /// 最大计数
        /// 达到此次数后触发效果
        /// </summary>
        public int maxCount = 5;

        /// <summary>
        /// 是否在计数时显示消息提示
        /// </summary>
        public bool showMessage = false;

        /// <summary>
        /// 计数归零时的消息文本（翻译key）
        /// </summary>
        public string removedMessageKey;

        /// <summary>
        /// 每次计数时的消息文本（翻译key）
        /// </summary>
        public string countMessageKey;

        /// <summary>
        /// 触发效果后是否移除健康状态
        /// true = 触发效果后移除（默认）
        /// false = 触发效果后重新计数
        /// </summary>
        public bool removeOnTrigger = true;

        /// <summary>
        /// 时间限制（游戏刻），超时后重置计数
        /// </summary>
        public int timeLimitTicks = 0;

        /// <summary>
        /// 睡眠计数模式（仅 counterType = Sleep 时生效）
        ///
        /// WakeNaturally（默认）= 睡够了自然醒才计一次：
        ///     判定完全委托原版 RestUtility.ShouldWakeUp，休息值未达 WakeThreshold 就被
        ///     叫醒（征兆、战斗、受伤等）一律不计，可有效防止"反复征兆 → 取消征兆 → 再入睡"刷计数；
        ///     死亡休眠（Biotech）结束也计入一次。
        /// FallAsleep = 一进入睡眠状态就计一次（旧版行为，保留兼容）：
        ///     检测原版 JobDriver.asleep 的上升沿，不判断是否睡够。
        /// </summary>
        public QING_SleepCountMode sleepCountMode = QING_SleepCountMode.WakeNaturally;

        /// <summary>
        /// 达到计数阈值后执行的通用奖励列表
        /// 支持所有 TraitRewardType：Hediff/SpawnItem/SkillBoost/GeneRandom/TraitGive/TraitRemove/Incident/Weather/WeaponUpgrade/NextStage 等
        /// </summary>
        public List<TraitRewardConfig> rewards = [];

        // 只允许一个自身替换作为结算前提，避免多目标部分成功后重试重复发奖。
        internal bool TryGetReplacement(out TraitRewardConfig replacement)
        {
            replacement = null;
            if (rewards == null) return true;
            foreach (var reward in rewards)
            {
                if (reward?.rewardType != TraitRewardType.TraitReplace) continue;
                if (replacement != null || reward.target != TraitRewardTarget.Self || !reward.IsValid)
                    return false;
                replacement = reward;
            }
            return true;
        }

        // 配置后只接受实际成果，不再响应通用工作结束计数。
        public EventSystem.CraftResultFilter craftResult;
        public EventSystem.TradeResultFilter tradeResult;

        public override IEnumerable<string> ConfigErrors(HediffDef parentDef)
        {
            foreach (var error in base.ConfigErrors(parentDef)) yield return error;
            if (craftResult != null && (counterType != CounterType.Craft || !craftResult.Valid) ||
                tradeResult != null && (counterType != CounterType.Trade || !tradeResult.Valid))
                yield return "成果筛选参数无效或与计数类型不符";
            if (!TryGetReplacement(out _))
                yield return "事件计数器只能配置一条有效的 Self 特性替换奖励，请检查新旧特性和等级。";
        }

        #region 击杀目标过滤配置（仅对Kill类型生效）

        /// <summary>
        /// 是否计算人类的击杀（默认true）
        /// true = 击杀人类/殖民者/敌人等计入
        /// false = 不计算人类
        /// </summary>
        public bool countHumans = true;

        /// <summary>
        /// 是否计算所有动物的击杀（包括普通动物+机械动物）（默认false）
        /// true = 击杀牛、鸡、阿尔法兽、机械公牛、机械犀牛等所有动物都计入
        /// false = 不计算任何动物（与原版血淬锻造一致）
        ///
        /// 注意：此选项同时影响普通动物和机械动物
        /// 如果需要排除特定动物种类，请使用黑名单(killTargetBlacklist)
        /// </summary>
        public bool countAnimals = false;

        /// <summary>
        /// 是否计算纯机械族的击杀（非动物的机械单位）（默认true）
        /// true = 击杀Scyther、Centipede等纯机械族计入
        /// false = 不计算纯机械族
        ///
        /// 注意：此选项只影响非动物的机械单位
        /// 机械动物（如机械公牛）受countAnimals控制
        /// </summary>
        public bool countMechanoids = true;

        /// <summary>
        /// 高级过滤：击杀目标白名单（可选）
        /// 如果配置了，只有列表中的ThingDef会被计入击杀数
        /// 白名单优先级高于类型开关
        /// </summary>
        public List<ThingDef> killTargetWhitelist;

        /// <summary>
        /// 高级过滤：击杀目标黑名单（可选）
        /// 列表中的ThingDef不会被计入击杀数
        /// 黑名单优先级最高（绝对拦截）
        /// </summary>
        public List<ThingDef> killTargetBlacklist;

        #endregion
    }

    /// <summary>
    /// 计数类型枚举
    /// </summary>
    public enum CounterType
    {
        /// <summary>受击次数</summary>
        Damage,

        /// <summary>击杀次数</summary>
        Kill,

        /// <summary>吃饭次数</summary>
        Eat,

        /// <summary>生病次数</summary>
        Sick,

        /// <summary>治疗次数</summary>
        Heal,

        /// <summary>建造次数</summary>
        Build,

        /// <summary>社交次数</summary>
        Social,

        /// <summary>采集次数</summary>
        Harvest,

        /// <summary>研究次数</summary>
        Research,

        /// <summary>睡眠次数（默认统计"睡够后自然醒"的次数，可用 sleepCountMode 改为统计"入睡"次数）</summary>
        Sleep,

        /// <summary>交易次数</summary>
        Trade,

        /// <summary>制作次数</summary>
        Craft,

        /// <summary>采矿次数</summary>
        Mine,

        /// <summary>修理次数</summary>
        Repair,

        /// <summary>烹饪次数</summary>
        Cook,

        /// <summary>屠宰次数</summary>
        Butcher,

        RangedHostileKill
    }

    /// <summary>
    /// 睡眠计数模式（配置项见 HediffCompProperties_QING_EventCounter.sleepCountMode）
    /// </summary>
    public enum QING_SleepCountMode
    {
        /// <summary>
        /// 睡够了自然醒才算一次（默认）
        /// 依据原版 RestUtility.ShouldWakeUp：休息值达到 WakeThreshold（成年人即满值）才成立，
        /// 因此"没睡够被叫醒 / 被征兆打断 / 因伤被唤醒"结束的睡眠一律不计入；
        /// 死亡休眠（Biotech）结束同样计入一次。
        /// </summary>
        WakeNaturally = 0,

        /// <summary>
        /// 一进入睡眠状态就算一次（旧版行为，保留兼容）
        /// 检测原版 JobDriver.asleep 的上升沿，不判断是否睡够，容易被反复征兆刷取。
        /// </summary>
        FallAsleep = 1
    }
}
