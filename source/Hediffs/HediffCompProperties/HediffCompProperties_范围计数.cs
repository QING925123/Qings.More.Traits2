using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 范围计数目标类型
    /// 每个条目只统计单一类型（分别统计、分别触发），避免多类型混合计数
    /// </summary>
    public enum RangeCountTargetType
    {
        /// <summary>尸体（范围内所有尸体，高效走 listerThings）</summary>
        Corpses,
        /// <summary>敌人（与宿主派系敌对且存活）</summary>
        Enemies,
        /// <summary>囚犯（殖民地囚犯）</summary>
        Prisoners,
        /// <summary>殖民者（自由殖民者）</summary>
        Colonists,
        /// <summary>盟友（非敌对、非囚犯、存活）</summary>
        Allies,
        /// <summary>所有存活Pawn</summary>
        AllPawns
    }

    /// <summary>
    /// 层级模式（二选一，由 levelMode 决定使用哪套参数）
    /// </summary>
    public enum RangeCountLevelMode
    {
        /// <summary>严重度同步：severity = 数量 × 系数（尸王式，靠 stages.minSeverity 生效）</summary>
        SeveritySync,
        /// <summary>层数增减：宿主须为 Hediff_QING_Level，达标向目标层数爬升，不达标逐层衰减</summary>
        LevelStack
    }

    /// <summary>
    /// 单个范围计数条目
    /// 每个目标类型独立一条配置：独立半径/阈值/层级模式/奖励
    /// </summary>
    public class RangeCountEntry
    {
        // ===== 统计配置 =====
        /// <summary>统计目标类型（单一类型）</summary>
        public RangeCountTargetType targetType = RangeCountTargetType.AllPawns;
        /// <summary>检测半径（格）[60]</summary>
        public float radius = 60f;
        /// <summary>检查间隔（tick，60=1秒）[60]</summary>
        public int checkIntervalTicks = 60;

        // ===== 达标判定 =====
        /// <summary>达标阈值：数量 &gt;= minCount 视为达标 [1]</summary>
        public int minCount = 1;
        /// <summary>数量封顶（0=不限）[0]</summary>
        public int maxCount = 0;

        // ===== 层级模式（二选一） =====
        /// <summary>层级模式 [SeveritySync]</summary>
        public RangeCountLevelMode levelMode = RangeCountLevelMode.SeveritySync;

        // —— SeveritySync 参数 ——
        /// <summary>每个目标折算的严重度 [1]</summary>
        public float severityPerCount = 1f;
        /// <summary>不达标时的保底严重度（防止 Hediff 因 severity&lt;=0 被移除）[0.01]</summary>
        public float idleSeverity = 0.01f;
        /// <summary>
        /// severity 下降时的「每次检查最大降幅」，用于实现渐进衰减。
        /// 0（默认）= 立即归零（保持旧行为）；
        /// 大于 0 = 每次检查最多下降这么多，尸体移出范围后加成会逐步消退而非瞬间消失。
        /// 注意：上升不受此限制（保证响应灵敏）。
        /// </summary>
        public float severityDownPerCheck = 0f;

        // —— LevelStack 参数 ——
        /// <summary>每 N 个目标 = 1 层（如每5具尸体=1层）[1]</summary>
        public int levelPerCount = 1;
        /// <summary>单次检查最多爬升层数 [1]</summary>
        public int levelUpPerCheck = 1;
        /// <summary>单次检查最多衰减层数（不达标时逐层衰减）[1]</summary>
        public int levelDownPerCheck = 1;

        // ===== 奖励（跃迁沿触发） =====
        /// <summary>从"未达标→达标"跃迁时执行的通用奖励（可选）</summary>
        public List<TraitRewardConfig> activeRewards;
        /// <summary>从"达标→未达标"跃迁时执行的通用奖励（可选）</summary>
        public List<TraitRewardConfig> lostRewards;
        /// <summary>跃迁时的消息翻译Key（空=不发）</summary>
        public string messageKey;
        /// <summary>消息类型（默认NeutralEvent）</summary>
        public MessageTypeDef messageType;
    }

    /// <summary>
    /// 通用范围计数组件 —— 配置
    ///
    /// 【功能】
    /// 周期性统计宿主周围指定类型目标的数量，支持两种层级模式：
    ///   1. SeveritySync：severity 直接同步数量（配合 stages.minSeverity 实现尸王式分级加成）
    ///   2. LevelStack：操作宿主 Hediff_QING_Level 的层数（达标爬升 / 不达标逐层衰减）
    /// 同时支持"达标/失去"跃迁时触发通用奖励（走 QING_TraitRewardExecutor）。
    ///
    /// 【使用方式】
    /// <li Class="QING_Traits.HediffCompProperties_QING_RangeCounter">
    ///     <entries>
    ///         <li>
    ///             <targetType>Corpses</targetType>
    ///             <radius>60</radius>
    ///             <minCount>1</minCount>
    ///             <levelMode>SeveritySync</levelMode>
    ///             <severityPerCount>1</severityPerCount>
    ///         </li>
    ///     </entries>
    /// </li>
    /// </summary>
    public class HediffCompProperties_QING_RangeCounter : HediffCompProperties
    {
        /// <summary>统计条目列表（每类目标一条，独立统计/独立触发）</summary>
        public List<RangeCountEntry> entries = [];

        public HediffCompProperties_QING_RangeCounter()
        {
            compClass = typeof(HediffComp_QING_RangeCounter);
        }
    }
}
