using RimWorld;
using Verse;

namespace QING_Traits.EventSystem
{
    /// <summary>
    /// 事件触发节点类型（代码预置的拦截点）
    ///
    /// 每个枚举值对应一个原版事件拦截点（Harmony 补丁）。
    /// 未来新增"触发点"时才需要在这里扩展枚举并补一个拦截补丁；
    /// 如果只是"同一触发点的新事件"，只需在 XML 添加节点 Def 实例，无需改代码。
    ///
    /// 已预置触发点（对应 PatchManager_EventTriggerNodes 中的补丁）：
    ///   Marriage           - 婚礼完成（新郎 + 新娘）
    ///   Birth              - 顺利分娩（生母；父亲由 XML 的 genderFilter=Female 过滤，需 Biotech DLC）
    ///   FamilyMemberDied   - 亲属死亡（在世者）
    ///   Resurrected        - 被复活（被复活者）
    ///   ParentsBothDied    - 双亲皆已离世（子女；由 PatchManager_Kill 的 Kill_Post 回调触发）
    ///   LegendaryCrafted   - 制造出传奇品质物品（制作者）
    ///   InspirationStarted - 获得灵感（灵感持有者）
    ///   PsychicBonded      - 建立/被建立心灵链接（链接双方，需 Biotech DLC）
    ///   WitnessedFleshShaping - 目睹血肉塑造（施法者所在地图全体殖民者，需 Anomaly DLC）
    ///   AuroraSeen         - 目睹极光（极光影响地图上的殖民者）
    ///   MechThreatDefeated - 击退机械集群 / 清理虫巢（获得对应思绪者）
    ///   BondWithAnimal     - 与动物建立羁绊（建立羁绊的殖民者）
    ///   ※ 骑士爵位事件不在此枚举中：由 Patch_职位晋升钩子 监听 Pawn_RoyaltyTracker.OnPostTitleChanged
    ///     （首次获得 Knight 爵位时触发），判定比仪式 Toil 时机更准确可靠。
    /// </summary>
    public enum QING_EventTriggerNodeType
    {
        /// <summary>未设置</summary>
        None,
        /// <summary>婚礼完成：新郎 + 新娘</summary>
        Marriage,
        /// <summary>顺利分娩：生母（需 Biotech DLC）</summary>
        Birth,
        /// <summary>亲属死亡：在世亲属</summary>
        FamilyMemberDied,
        /// <summary>被复活：被复活者</summary>
        Resurrected,
        /// <summary>双亲皆已离世：子女（父母关系 ≥2 且全部死亡；由 Kill_Post 回调触发）</summary>
        ParentsBothDied,
        /// <summary>制造出传奇品质物品：制作者</summary>
        LegendaryCrafted,
        /// <summary>获得灵感：灵感持有者</summary>
        InspirationStarted,
        /// <summary>建立/被建立心灵链接：链接双方（需 Biotech DLC）</summary>
        PsychicBonded,
        /// <summary>目睹血肉塑造：施法者所在地图的全体殖民者（需 Anomaly DLC）</summary>
        WitnessedFleshShaping,
        /// <summary>目睹极光：极光影响地图上的殖民者</summary>
        AuroraSeen,
        /// <summary>击退机械集群 / 清理虫巢：获得对应思绪者</summary>
        MechThreatDefeated,
        /// <summary>与动物建立羁绊：建立羁绊的殖民者</summary>
        BondWithAnimal,
        PatientTended,
        ResearchCompleted,
        ProstheticInstalled,
        TradeCompleted,
        CraftResult,
        TradeResult
    }

    /// <summary>
    /// 事件触发节点定义（QING_EventTriggerNodeDef）
    ///
    /// 【定位】
    /// 把一个"触发点"（如结婚）绑定到一个"事件"（QING_EventDef）。
    /// 同一个节点类型可以创建多个实例，分别绑定不同事件、配不同过滤条件。
    ///
    /// 【典型用法】
    ///   &lt;QING_Traits.EventSystem.QING_EventTriggerNodeDef&gt;
    ///       &lt;defName&gt;QING_Node_Marriage&lt;/defName&gt;
    ///       &lt;nodeType&gt;Marriage&lt;/nodeType&gt;
    ///       &lt;eventKey&gt;QING.Event.Marriage&lt;/eventKey&gt;
    ///       &lt;enabled&gt;true&lt;/enabled&gt;
    ///       &lt;genderFilter&gt;Female&lt;/genderFilter&gt;  &lt;!-- 可选：只对女性触发 --&gt;
    ///   &lt;/QING_Traits.EventSystem.QING_EventTriggerNodeDef&gt;
    ///
    /// 【过滤条件】
    /// 过滤逻辑在代码中判断（见 PatchManager_EventTriggerNodes.TriggerNodes），
    /// 未来可在本类扩展更多过滤字段（如只限新郎/新娘、心情/技能条件等）。
    /// </summary>
    public class QING_EventTriggerNodeDef : Def
    {
        /// <summary>
        /// 节点类型：对应代码预置的拦截点（必填）
        /// </summary>
        public QING_EventTriggerNodeType nodeType = QING_EventTriggerNodeType.None;

        /// <summary>
        /// 关联的事件 key（对应 QING_EventDef.key，必填）
        /// 触发时调用 Qing_EventTriggerCenter.TryTrigger(pawn, eventKey)
        /// </summary>
        public string eventKey;

        /// <summary>
        /// 总开关：false 时该节点完全不触发（保留 Def 但禁用），默认 true
        /// </summary>
        public bool enabled = true;

        /// <summary>
        /// 只对玩家派系角色触发（默认 true）：
        /// true = 仅 pawn.Faction == Faction.OfPlayer（殖民者/奴隶）触发，敌人/访客/盟友不触发；
        /// false = 任何阵营的小人都可触发（慎用，可能被敌对派系频繁触发）。
        /// 参考 VSIE 的 TryDevelopNewTrait 中的 pawn.Faction == Faction.OfPlayer 判定。
        /// </summary>
        public bool requirePlayerFaction = true;

        /// <summary>
        /// 目标性别过滤（可选）：只对指定性别的小人触发；null/不写 = 不过滤
        /// 例：Male=只对男性；Female=只对女性
        /// </summary>
        public Gender? genderFilter;

        public CraftResultFilter craftResult;
        public TradeResultFilter tradeResult;

        public override System.Collections.Generic.IEnumerable<string> ConfigErrors()
        {
            foreach (var error in base.ConfigErrors()) yield return error;
            if ((nodeType == QING_EventTriggerNodeType.CraftResult) != (craftResult != null) ||
                (nodeType == QING_EventTriggerNodeType.TradeResult) != (tradeResult != null))
                yield return "成果节点类型与筛选条件不匹配";
            if (craftResult?.Valid == false || tradeResult?.Valid == false)
                yield return "成果筛选条件无效";
        }
    }
}
