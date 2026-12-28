using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.EventSystem
{
    public sealed class EventTagRule
    {
        public string tag;
        public int count = 1;
        // 非空时仅匹配指定灵感或战斗经历，匹配成功则替代整组默认规则。
        public string context;
    }

    /// <summary>
    /// 事件定义（QING_EventDef）
    ///
    /// 【定位】
    /// 事件触发框架的核心数据载体 —— 一个 Def 描述"某个游戏事件发生时，该触发什么奖励"。
    /// 事件触发点由未来的事件补丁（EventPatches/ 文件夹）通过 Harmony 补丁拦截原生方法，
    /// 然后调用 Qing_EventTriggerCenter.TryTrigger(pawn, key) 触发本 Def。
    ///
    /// 【奖励桥接】
    /// rewards 复用通用奖励配置 List&lt;TraitRewardConfig&gt;，
    /// 实际发放全部交给 QING_TraitRewardExecutor.ExecuteRewardList(...) 执行，
    /// 因此支持该执行器已支持的所有奖励类型（Hediff/Mood/TraitGive/GeneGive/技能/灵感/荣誉等）。
    ///
    /// 【XML 配置示例】（完整模板见 Defs/EventDefs/QING_EventDefs.xml）
    /// &lt;QING_Traits.EventSystem.QING_EventDef&gt;
    ///     &lt;defName&gt;QING_Event_Marriage&lt;/defName&gt;
    ///     &lt;key&gt;QING.Event.Marriage&lt;/key&gt;
    ///     &lt;chance&gt;0.1&lt;/chance&gt;
    ///     &lt;cooldownTicks&gt;-1&lt;/cooldownTicks&gt;
    ///     &lt;oncePerPawn&gt;true&lt;/oncePerPawn&gt;
    ///     &lt;rewards&gt;
    ///         &lt;li&gt;
    ///             &lt;rewardType&gt;TraitGive&lt;/rewardType&gt;
    ///             &lt;target&gt;Self&lt;/target&gt;
    ///             &lt;traitDef&gt;QING_Trait_XXX&lt;/traitDef&gt;
    ///             &lt;traitDegree&gt;0&lt;/traitDegree&gt;
    ///         &lt;/li&gt;
    ///     &lt;/rewards&gt;
    ///     &lt;letterTitleKey&gt;QING_EventTitle&lt;/letterTitleKey&gt;
    ///     &lt;letterTextKey&gt;QING_EventText&lt;/letterTextKey&gt;
    /// &lt;/QING_Traits.EventSystem.QING_EventDef&gt;
    /// </summary>
    public class QING_EventDef : Def, ITraitRewardEffectConfig
    {
        /// <summary>
        /// 总开关：false 时该事件完全禁用（保留 Def 但不生效），默认 true
        /// 用于临时关闭某事件而无需删除 XML
        /// </summary>
        public bool enabled = true;

        /// <summary>
        /// 所需 DLC 包名（如 "Biotech" / "Royalty"）；为空 = 不限制。
        /// 触发中心在概率判定前拦截：对应 DLC 未激活时事件直接不触发。
        /// 例：生子事件依赖 Biotech，授勋事件依赖 Royalty。
        /// </summary>
        public string requiredDlc;

        /// <summary>
        /// 事件唯一标识（字符串 key）
        /// 事件补丁调用 Qing_EventTriggerCenter.TryTrigger(pawn, key) 时用它匹配本 Def。
        /// 约定格式：QING.Event.事件名（如 "QING.Event.Marriage"）
        /// </summary>
        public string key;

        /// <summary>
        /// 触发概率 0~1，默认 1（必然触发）。
        /// 概率判定使用 MPSafeRandom.Chance 保证联机跨端一致。
        /// 参考 VSIE 事件特性系统：常用 0.1（10%）
        /// </summary>
        public float chance = 1f;

        /// <summary>
        /// 冷却时间（tick），-1 = 无冷却（默认）。
        /// 触发成功后，同一 Pawn 在该时间内不会再次触发同一事件。
        /// 常用值参考：1天 = 60000，半天 = 30000
        /// </summary>
        public int cooldownTicks = -1;

        /// <summary>
        /// 每人一生一次：true 时每个 Pawn 只能触发一次该事件，默认 false。
        /// 参考 VSIE 的 pawnsWithAdditionalTrait（每人最多获得一次额外特性）
        /// </summary>
        public bool oncePerPawn = false;

        /// <summary>
        /// 奖励配置列表（桥接 QING_TraitRewardExecutor 通用奖励执行器）
        /// 每个 TraitRewardConfig 的 target 决定作用对象（Self/Organizer/AllColonists/...）
        /// 注意：当 useTraitChoices=true 时，本列表不生效（改走三选一弹窗流程）
        /// </summary>
        public List<TraitRewardConfig> rewards = [];

        // ==================== 特性三选一配置（可选，启用后替代固定 rewards 流程） ====================

        /// <summary>
        /// 启用"特性三选一"弹窗流程（类似 VSIE 的 Dialog_TraitChoices）：
        /// 触发后抽取 N 个合法候选特性 → 发一封信（可延迟）→ 点开弹窗三选一 → 确认后发放。
        /// 启用时 rewards 列表不执行。
        /// </summary>
        public bool useTraitChoices = false;

        /// <summary>
        /// 弹窗候选特性数量（默认 3 = 三选一）
        /// </summary>
        public int traitChoicesCount = 3;

        /// <summary>
        /// 候选范围：true=只抽 QING_ 前缀特性；false=全游戏特性（含原版）【默认 false】
        /// </summary>
        /// <remarks>
        /// 已被 <see cref="choiceTraitPoolKey"/> 取代，仅为旧版 XML 兼容而保留。
        /// 两者同时存在时 choiceTraitPoolKey 优先。
        /// </remarks>
        [System.Obsolete("已由 choiceTraitPoolKey 取代，仅为旧版 XML 兼容保留；新内容请用特性池。", false)]
        public bool choiceOnlyQINGTraits = false;

        /// <summary>
        /// 候选特性白名单（可选）：配置后只从该列表内的特性中抽取候选；
        /// 留空/null = 不限制（按 choiceOnlyQINGTraits 决定全特性或 QING 特性）。
        /// 典型用法：让特定事件限定特性池（如"大病初愈"只出医疗/坚韧类特性）。
        /// </summary>
        /// <remarks>
        /// 已被 <see cref="choiceTraitPoolKey"/> 取代，仅为旧版 XML 兼容而保留。
        /// 现在要限定范围，请改用特性池（QING_Pool_*），它能带标签、带稀有度、带组合筛选。
        /// </remarks>
        [System.Obsolete("已由 choiceTraitPoolKey 取代，仅为旧版 XML 兼容保留；新内容请用特性池。", false)]
        public List<TraitDef> choiceTraitPool;

        /// <summary>
        /// 【推荐】候选特性池 key（如 QING_Pool_QING / QING_Pool_All / QING_Pool_Tag:QING_TraitTag_Personality）。
        /// </summary>
        /// <remarks>
        /// 填了就完全走特性池系统：Def 级筛选（前缀/标签/稀有度/commonality/黑名单）
        /// 由池定义，Pawn 级适配由 <see cref="choiceFitMode"/> 决定，
        /// 权重仍取玩家设置里的刷新率（commonality）。
        /// 留空则退回 choiceOnlyQINGTraits + choiceTraitPool 的旧逻辑。
        /// </remarks>
        public string choiceTraitPoolKey;
        public List<EventTagRule> choiceTagRules;

        /// <summary>
        /// 走池时的 Pawn 适配闸门档位【默认 Full】。
        /// None = 只按池筛，不看小人；Minimal = 再加「已拥有 / 与现有特性冲突」；
        /// Full = 再加 kindDef 禁用、工作类型与工作标签、强制热情、背景故事禁用。
        /// </summary>
        /// <remarks>
        /// Full 与旧的 IsTraitAllowedForPawn（8 条）等价 —— 保持默认即可，
        /// 只有「故意想让候选忽略小人适性」的极端事件才需要下调。
        /// </remarks>
        public TraitPool.TraitFitMode choiceFitMode = TraitPool.TraitFitMode.Full;

        /// <summary>
        /// 弹窗是否允许取消（true=关闭弹窗后信封保留，可稍后再选；false=必须选择才能关闭）
        /// </summary>
        public bool choiceAllowCancel = true;

        /// <summary>
        /// 信封标题【直接文本】（默认中文，直接写在本 Def XML 中）
        /// 英文翻译通过 Languages/English/InjectedDefs/ 覆盖本字段（DefInjected 机制）。
        /// 支持 {PAWN_nameDef}/{PAWN_label} 等命名占位符。
        /// </summary>
        public string choiceTitle;

        /// <summary>
        /// 信封正文【直接文本】（默认中文，语言美化文案，直接写在本 Def XML 中）
        /// 英文翻译通过 InjectedDefs 覆盖。支持 {PAWN_nameDef}/{PAWN_label}。
        /// 注意：不要把"请选择其中一种特质"这类选择提示写进这里，
        /// 它会同时出现在随机模式的结果信中，非常出戏；选择提示由弹窗统一显示（通用文案）。
        /// </summary>
        public string choiceText;

        // ==================== 通知配置（可选） ====================

        /// <summary>信函标题翻译 key（可选，配合 letterTextKey 使用）</summary>
        public string letterTitleKey;

        /// <summary>信函正文翻译 key（可选）</summary>
        public string letterTextKey;

        /// <summary>
        /// 浮动消息【翻译 key】（可选，与信函二选一）
        /// 在 Keyed 翻译文件中定义，显示时自动本地化；支持 {PAWN} 命名占位符。
        /// 例：&lt;QING.Event.Marriage.Message&gt;{PAWN_nameDef} 在婚后发生了心态变化。&lt;/QING.Event.Marriage.Message&gt;
        /// </summary>
        public string messageText;

        /// <summary>消息类型：Positive / Negative / Warning / Neutral，默认 Neutral</summary>
        public string messageType = "Neutral";

        #region ITraitRewardEffectConfig 接口实现

        /// <summary>
        /// 有效性：存在至少一个合法奖励配置
        /// </summary>
        public bool IsValid
        {
            get { return rewards != null && rewards.Any(r => r != null && r.IsValid); }
        }

        /// <summary>
        /// 获取有效冷却（保留接口语义，供未来统一冷却框架使用）
        /// </summary>
        public int GetEffectiveCooldown(int fallbackGlobalCooldown)
        {
            return cooldownTicks >= 0 ? cooldownTicks : fallbackGlobalCooldown;
        }

        // 显式接口实现（与 TraitRewardEffectConfigBase 保持一致的风格）
        List<TraitRewardConfig> ITraitRewardEffectConfig.Rewards => rewards;
        string ITraitRewardEffectConfig.LetterTitleKey => letterTitleKey;
        string ITraitRewardEffectConfig.LetterTextKey => letterTextKey;
        string ITraitRewardEffectConfig.MessageText => messageText;
        string ITraitRewardEffectConfig.MessageType => messageType;

        #endregion
    }
}
