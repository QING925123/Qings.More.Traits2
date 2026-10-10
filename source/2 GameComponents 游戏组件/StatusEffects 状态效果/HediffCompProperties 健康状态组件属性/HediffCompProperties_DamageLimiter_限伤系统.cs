using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    #region 枚举定义

    /// <summary>
    /// 冷却模式枚举
    /// </summary>
    public enum LimitCooldownMode
    {
        /// <summary>
        /// 只在所有次数用完后才进入冷却
        /// 冷却结束后自动恢复全部次数
        /// </summary>
        AfterChargesExhausted,

        /// <summary>
        /// 每次触发都进入小冷却（cooldownTicksPerTrigger）
        /// 次数用完后再进入大冷却（cooldownTicks）
        /// </summary>
        PerTriggerAndAfterExhausted,

        /// <summary>
        /// 周期性重置模式：
        /// 不管次数剩多少，每隔 cooldownTicks 就强制刷新一次次数
        /// 适合「每天5次免伤」这种场景
        /// </summary>
        PeriodicResetCharges
    }

    /// <summary>
    /// 次数用尽/冷却结束后的到期行为枚举
    /// </summary>
    public enum LimitExpireAction
    {
        /// <summary>
        /// 什么都不做（冷却结束后自动恢复次数）
        /// 这是默认行为
        /// </summary>
        DoNothing,

        /// <summary>
        /// 移除指定的特性（traitDefNamesToRemove列表）
        /// </summary>
        RemoveTraits,

        /// <summary>
        /// 移除整个宿主Hediff（配合 removeParentHediffOnExpire = true）
        /// </summary>
        RemoveParentHediff,

        /// <summary>
        /// 给新的Hediff + 清理自身（临时buff到期切换）
        /// </summary>
        GiveHediffsAndCleanup
    }

    #endregion

    #region 资源消耗配置类

    /// <summary>
    /// 限伤触发时的资源消耗配置
    /// （深化扩展用，可空）
    /// </summary>
    public class LimitResourceCostConfig
    {
        /// <summary>
        /// 资源类型字符串：
        /// - "Psyfocus" ：灵熵（PsychicEntropy，Royalty DLC 可用）
        /// - "SeverityOf:{defName}"：宿主某个Hediff的Severity（自定义资源池模式）
        /// </summary>
        public string resourceType = "Psyfocus";

        /// <summary>
        /// 每被「限掉1点伤害」消耗多少资源
        /// 例：costPerLimitedDamage = 0.2，实际伤害10，限到6
        /// → 被限掉了4点 → 消耗 4 * 0.2 = 0.8 资源
        /// </summary>
        public float costPerLimitedDamage = 0f;

        /// <summary>
        /// 资源不足时的行为：
        /// true  = 资源不够就直接不触发限伤（失败）
        /// false = 资源不够就把剩下的扣到0，剩下的差额免费扛掉（软失败）
        /// </summary>
        public bool failIfInsufficient = false;
    }

    #endregion

    /// <summary>
    /// 限伤系统组件属性（XML配置层，全部默认无效，配置了才生效）
    /// 
    /// ═══════════ 使用场景速查 ═══════════
    /// 1. 最大限伤（单次伤害上限）：  配置 maxDamagePerHit
    /// 2. 最小限伤（单次伤害下限）：  配置 minDamagePerHit
    /// 3. 限伤有次数：                配置 totalCharges（-1为无限）
    /// 4. 用完冷却N天：               cooldownTicks=N*60000
    /// 5. 每N小时渐进恢复1次：        chargeRecoveryIntervalTicks=N*2500
    /// 6. 到期移除某特性：            expireAction=RemoveTraits + traitDefNamesToRemove
    /// 7. 到期移除本状态：            removeParentHediffOnExpire = true
    /// 8. 只对子弹伤害有效：          onlyWorkForDamageDefs 加 Bullet
    /// 9. 触发反伤攻击者：            reflectDamageHediffToAttacker + reflectDamageSeverityPerDamage
    /// 10.触发叠层印记：             giveHediffToSelfOnTrigger + giveHediffToSelfSeverityPerTrigger
    ///                              + giveHediffToSelfUseLevelStack（true=叠层状态走叠层组件 +N 层）
    /// </summary>
    public class HediffCompProperties_DamageLimiter : HediffCompProperties
    {
        // ══════════════════════════════════════
        // A. 核心限伤参数（默认0 = 无效）
        // ══════════════════════════════════════

        /// <summary>
        /// 【最大限伤】单次伤害上限（超过就截断到这个值）
        /// 默认值：0 = 不启用最大限伤
        /// </summary>
        public float maxDamagePerHit = 0f;

        /// <summary>
        /// 【最小限伤】单次伤害下限（低于就抬到这个值，用于「保底伤害」）
        /// 默认值：0 = 不启用最小限伤
        /// </summary>
        public float minDamagePerHit = 0f;

        // ══════════════════════════════════════
        // B. 次数限制（默认-1 = 无限次）
        // ══════════════════════════════════════

        /// <summary>
        /// 【最大限伤】可用总次数，-1 = 无限次
        /// 如果 separateChargesForMinLimit = false，则最小限伤共用这个次数池
        /// </summary>
        public int totalCharges = -1;

        /// <summary>
        /// 每次触发「最大限伤」消耗几次次数（默认1）
        /// </summary>
        public int chargesConsumedOnMaxLimit = 1;

        /// <summary>
        /// 每次触发「最小限伤」消耗几次次数（默认1）
        /// </summary>
        public int chargesConsumedOnMinLimit = 1;

        /// <summary>
        /// 是否为「最小限伤」使用独立的次数池
        /// false = 最大/最小限伤共用 totalCharges
        /// true  = 最小限伤使用 totalChargesForMin 独立计数
        /// </summary>
        public bool separateChargesForMinLimit = false;

        /// <summary>
        /// 「最小限伤」的独立总次数（仅 separateChargesForMinLimit=true 时生效）
        /// -1 = 无限次
        /// </summary>
        public int totalChargesForMin = -1;

        // ══════════════════════════════════════
        // C. 冷却机制（默认0 = 无冷却）
        // ══════════════════════════════════════

        /// <summary>
        /// 冷却模式，见 LimitCooldownMode 枚举
        /// </summary>
        public LimitCooldownMode cooldownMode = LimitCooldownMode.AfterChargesExhausted;

        /// <summary>
        /// 大冷却总时长（tick）
        /// 常用换算：
        /// 1 小时 = 2500 tick
        /// 1 天   = 60000 tick
        /// 3 天   = 180000 tick
        /// </summary>
        public int cooldownTicks = 0;

        /// <summary>
        /// 每次成功触发后的小冷却（防止连击连续触发）
        /// 只在 cooldownMode = PerTriggerAndAfterExhausted 时生效
        /// </summary>
        public int cooldownTicksPerTrigger = 0;

        // ══════════════════════════════════════
        // D. 渐进恢复次数（默认0 = 不启用）
        // ══════════════════════════════════════

        /// <summary>
        /// 【最大限伤】每隔多少 tick 自动恢复 1 次次数
        /// 冷却期间不会恢复；恢复不会超过 totalCharges
        /// 常用换算：
        /// 1 小时 = 2500 tick
        /// 6 小时 = 15000 tick
        /// 1 天   = 60000 tick
        /// 默认 0 = 不启用渐进恢复
        /// 
        /// 例：totalCharges=8，chargeRecoveryIntervalTicks=15000
        /// → 每 6 小时自动恢复 1 次，最多恢复到 8 次
        /// </summary>
        public int chargeRecoveryIntervalTicks = 0;

        /// <summary>
        /// 【最小限伤】次数渐进恢复间隔
        /// 仅 separateChargesForMinLimit = true 时生效
        /// 默认 0 = 不启用
        /// </summary>
        public int chargeRecoveryIntervalTicksForMin = 0;

        // ══════════════════════════════════════
        // E. 到期行为（次数用尽后）
        // ══════════════════════════════════════

        /// <summary>
        /// 到期行为枚举，见 LimitExpireAction
        /// </summary>
        public LimitExpireAction expireAction = LimitExpireAction.DoNothing;

        /// <summary>
        /// 到期时要移除的特性DefName列表
        /// （仅当 expireAction = RemoveTraits 时使用）
        /// </summary>
        public List<string> traitDefNamesToRemove = null;

        /// <summary>
        /// 到期时是否移除整个宿主Hediff（本组件所在的Hediff）
        /// </summary>
        public bool removeParentHediffOnExpire = false;

        /// <summary>
        /// 到期时是否只移除本Comp（保留宿主Hediff的其他Comp和基础效果）
        /// 注意：和 removeParentHediffOnExpire 同时true时，removeParent优先
        /// </summary>
        public bool removeThisCompOnlyOnExpire = false;

        /// <summary>
        /// 到期时给宿主添加的Hediff DefName列表（可以加冷却Debuff、虚弱Debuff等）
        /// </summary>
        public List<string> hediffDefNamesToGiveOnExpire = null;

        /// <summary>
        /// 到期时执行的通用奖励列表（可选，优先于 hediffDefNamesToGiveOnExpire / traitDefNamesToRemove）
        /// 统一走 QING_TraitRewardExecutor，支持 Hediff / TraitRemove / Mood / SpawnItem 等全部奖励类型
        /// 核心限伤逻辑不变，仅到期效果接入通用奖励系统
        /// </summary>
        public List<TraitRewardConfig> expireRewards = null;

        /// <summary>
        /// 到期时发送的消息翻译Key
        /// 留空 = 不发消息
        /// </summary>
        public string expireMessageKey = null;

        // ══════════════════════════════════════
        // F. 触发后奖励/联动效果（深化扩展）
        // ══════════════════════════════════════

        /// <summary>
        /// 触发限伤时，给攻击者反伤的Hediff DefName
        /// 例：填 Burn（灼伤），再配 Severity 倍率，就能「限伤反烧攻击者」
        /// 空 = 不反伤
        /// </summary>
        public string reflectDamageHediffToAttacker = null;

        /// <summary>
        /// 每「限掉1点伤害」，给攻击者叠加多少Severity
        /// 例：限掉了4点伤害，倍率0.5 → 给攻击者 Severity = 4 * 0.5 = 2
        /// </summary>
        public float reflectDamageSeverityPerDamage = 0f;

        /// <summary>
        /// 每次限伤成功时，给宿主自己加的Hediff DefName（比如叠层印记）
        /// 再配合动态Stage系统，就能实现「限伤越多越强」
        /// </summary>
        public string giveHediffToSelfOnTrigger = null;

        /// <summary>
        /// 每次限伤成功（不管限了几点）给自身Hediff加多少Severity
        /// 例：填 1 = 每次触发叠一层
        /// </summary>
        public float giveHediffToSelfSeverityPerTrigger = 0f;

        /// <summary>
        /// 叠层兼容模式（配合叠层组件）：
        /// true  = 目标状态走「叠层组件」Hediff_QING_Level，每次触发 +N 层
        ///         （层数由 giveHediffToSelfSeverityPerTrigger 四舍五入取整，最低 1 层），
        ///         正确触发叠层计时器/层级触发效果；
        /// false = 按普通 Hediff 加严重度处理（默认）。
        /// 例：成长护符叠 QING_Hediff_StackMark（可堆叠层级状态）时设为 true。
        /// </summary>
        public bool giveHediffToSelfUseLevelStack = false;

        /// <summary>
        /// 每次触发限伤时消耗的资源配置（可空）
        /// 比如灵熵不够就不能限伤，避免无限制白嫖
        /// </summary>
        public LimitResourceCostConfig resourceCost = null;

        // ══════════════════════════════════════
        // G. 过滤条件（只对特定伤害/部位生效）
        // ══════════════════════════════════════

        /// <summary>
        /// 只对这些伤害Def生效（白名单）
        /// 空列表 = 所有伤害类型都生效
        /// 例：Bullet、BulletSharp、MeleeBlunt 等
        /// </summary>
        public List<string> onlyWorkForDamageDefs = null;

        /// <summary>
        /// 排除的伤害Def（黑名单，优先级高于白名单）
        /// 例：填 Flame（火焰），就不会拦截火烧
        /// </summary>
        public List<string> excludeDamageDefs = null;

        /// <summary>
        /// 只对这些 BodyPartTag 生效（空 = 全身有效）
        /// 例：只拦头部 → 填 "CoveringSkinHead" 或 Head相关tag
        /// </summary>
        public List<string> onlyWorkForBodyPartTags = null;

        // ══════════════════════════════════════
        // H. 展示相关
        // ══════════════════════════════════════

        /// <summary>
        /// 是否在 Hediff 标签的括号里显示
        /// 例：「坚韧护符（最大≤6 · 5/8次 · 冷却2.1天）」
        /// </summary>
        public bool showInLabel = true;

        /// <summary>
        /// 触发时是否显示飘字（Mote）
        /// </summary>
        public bool showMoteOnTrigger = true;

        /// <summary>
        /// 「最大限伤」触发时的飘字内容
        /// 留空（默认）即回退到 Keyed 翻译 key QING_DamageLimiter_Mote_MaxLimit，
        /// 由 HediffComp_DamageLimiter.InternalOnMaxLimited 的空值分支处理
        /// </summary>
        public string moteTextMax = null;

        /// <summary>
        /// 「最小限伤」触发时的飘字内容
        /// 留空（默认）即回退到 Keyed 翻译 key QING_DamageLimiter_Mote_MinLimit
        /// </summary>
        public string moteTextMin = null;

        /// <summary>
        /// 次数渐进恢复 +1 时是否飘字
        /// 默认 true（用户已确认需要）
        /// </summary>
        public bool showMoteOnChargeRecovery = true;

        /// <summary>
        /// 次数渐进恢复飘字内容（{0}会替换为恢复后的剩余次数）
        /// 留空（默认）即回退到 Keyed 翻译 key QING_DamageLimiter_Mote_ChargeRecovery
        /// </summary>
        public string moteTextChargeRecovery = null;

        /// <summary>
        /// 默认构造：告诉 RimWorld 这个 Props 对应哪个 Comp 类
        /// </summary>
        public HediffCompProperties_DamageLimiter()
        {
            compClass = typeof(HediffComp_DamageLimiter);
        }
    }
}
