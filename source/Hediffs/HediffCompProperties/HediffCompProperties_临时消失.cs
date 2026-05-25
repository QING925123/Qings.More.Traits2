using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 临时消失组件属性：配置时间限制型Hediff的行为
    /// 
    /// 设计意图：
    /// 参考 Polarisbloc 的 HediffComp_Disappears 和 DestroyPartWhenRemoved
    /// 创建通用的时间限制型Hediff组件，用于各种需要自动过期的场景
    /// 
    /// 使用场景：
    /// - 临时Buff效果（如药物增强、灵感加成、战斗狂暴）
    /// - 有时效性的状态效果（如恐惧、麻痹、中毒）
    /// - 需要倒计时显示的效果（如护盾充能、技能冷却）
    /// - 任何需要在指定时间后自动移除或衰减的Hediff
    /// 
    /// 与原版HediffComp_Disappears的区别：
    /// 1. 支持多种消失模式（即时/衰减/阶梯/暂停）
    /// 2. 支持到期后的自定义回调效果
    /// 3. 支持暂停/继续功能（未征召时暂停）
    /// 4. 提供丰富的UI显示（倒计时、进度条、调试信息）
    /// 5. 内置CompPostMerged支持，同类型Hediff合并时取最大时间
    /// 
    /// XML配置示例：
    /// <li Class="QING_Traits.HediffCompProperties_TemporaryDuration">
    ///   <durationTicks>25000</durationTicks>           <!-- 持续时间：约7游戏小时 -->
    ///   <disappearMode>DecaySeverity</disappearMode>   <!-- 衰减模式 -->
    ///   <severityDecayRate>0.0005</severityDecayRate>  <!-- 每tick衰减量 -->
    ///   <removeOnExpire>true</removeOnExpire>          <!-- 到期后移除 -->
    ///   <pauseWhenUndrafted>true</pauseWhenUndrafted>  <!-- 未征召暂停 -->
    ///   <showCountdownLabel>true</showCountdownLabel>  <!-- 显示倒计时 -->
    /// </li>
    /// </summary>
    public class HediffCompProperties_TemporaryDuration : HediffCompProperties
    {
        /// <summary>
        /// 持续时间（tick），0=不消失
        /// 默认60000 tick = 约16.7游戏小时 = 约10游戏天
        /// 常用值参考：
        /// - 2500 = 约42秒（短期战斗Buff）
        /// - 25000 = 约7小时（中期状态效果）
        /// - 60000 = 约16.7小时（长期特性增强）
        /// - 120000 = 约33.3小时（超长持续效果）
        /// </summary>
        public int durationTicks = 60000;

        /// <summary>
        /// 消失模式：
        /// - InstantRemove: 到期立即移除（最简单，适合纯计时器）
        /// - DecaySeverity: 逐渐降低严重度直到自然消失（适合渐进式效果）
        /// - StagedDecay: 阶梯式衰减，越接近结束衰减越快（适合紧迫感效果）
        /// - PauseThenRemove: 先暂停效果（降低严重度），最后移除（适合预警式效果）
        /// </summary>
        public DisappearMode disappearMode = DisappearMode.InstantRemove;

        /// <summary>
        /// 严重度衰减速率（每tick），仅在DecaySeverity模式下有效
        /// 默认0.001表示每tick减少0.1%严重度
        /// 计算公式：severityAdjustment -= severityDecayRate
        /// 示例：初始严重度1.0，速率0.001，约1000tick（17秒）后完全消失
        /// </summary>
        public float severityDecayRate = 0.001f;

        /// <summary>
        /// 到期时是否移除自身
        /// true: 到期后自动移除Hediff（推荐用于大多数场景）
        /// false: 到期后保留Hediff但不再生效（可用于标记用途）
        /// </summary>
        public bool removeOnExpire = true;

        /// <summary>
        /// 到期时触发的效果列表（可选）
        /// 可用于实现到期后的连锁反应，如：
        /// - Buff结束后施加Debuff
        /// - 状态转换（从狂暴变为虚弱）
        /// - 触发其他能力或事件
        /// </summary>
        public List<HediffToAddConfig> effectsOnExpire;

        /// <summary>
        /// 是否在未征召时暂停计时
        /// true: Pawn未征召时不消耗时间（适合战斗专用Buff）
        /// false: 无论是否征召都正常倒计时（适合被动效果）
        /// </summary>
        public bool pauseWhenUndrafted = false;

        /// <summary>
        /// 是否显示倒计时标签
        /// true: 在健康面板显示剩余时间（如 "2.5h"、"30m"、"15s"）
        /// false: 不显示额外信息（保持界面简洁）
        /// </summary>
        public bool showCountdownLabel = true;

        /// <summary>
        /// 是否将严重度与时间进度强制同步
        /// true: 严重度跟随时间进度变化，启用后Hediff的stage切换将与倒计时精准联动
        ///      具体曲线形状由 syncCurveType 决定
        /// false: 保持原有行为（通过各模式的衰减算法自然变化严重度）
        /// 
        /// 适用场景：
        /// - 需要按时间精确控制stage切换的效果（如护盾充能、预警状态、多阶段Buff）
        /// - 希望效果强度随时间以特定曲线减弱的场景
        /// - PauseThenRemove模式下解决"严重度与进度脱钩"问题
        /// 
        /// 注意事项：
        /// - 此选项会覆盖其他模式对严重度的修改，启用后severityDecayRate等参数失效
        /// - 与Hediff的minSeverity/maxSeverity stage配置配合使用效果最佳
        /// - 需配合 syncCurveType 选择合适的曲线类型
        /// 
        /// XML示例：
        /// &lt;syncSeverityToProgress&gt;true&lt;/syncSeverityToProgress&gt;
        /// &lt;syncCurveType&gt;EarlyStrong&lt;/syncCurveType&gt;
        /// </summary>
        public bool syncSeverityToProgress = false;

        /// <summary>
        /// 严重度同步曲线类型，仅在 syncSeverityToProgress=true 时生效
        /// 控制严重度随时间进度的变化曲线，不同的曲线产生不同的"手感"
        /// 
        /// 曲线对照表（progress=时间进度 0.0~1.0）：
        /// ┌───────────────┬──────────────────────┬──────────────────────────────┐
        /// │ 曲线类型       │ 公式                  │ 行为特征                     │
        /// ├───────────────┼──────────────────────┼──────────────────────────────┤
        /// │ Linear        │ 1 - progress          │ 匀速下降，每10%时间降0.1严重度│
        /// │ EarlyStrong   │ (1-progress)²         │ 前期满效果，后期骤降         │
        /// │ LateStrong    │ 1 - progress²         │ 前期快速下降，后期缓慢       │
        /// │ Step          │ 分4段阶梯(0.75/0.5/0.25/0)│ 每25%切换一次阶段           │
        /// └───────────────┴──────────────────────┴──────────────────────────────┘
        /// 
        /// 各曲线典型数值示例（总时长100%）：
        /// ┌──────────┬────────┬───────────┬──────────┬──────────┐
        /// │ 时间进度 │ Linear │ EarlyStr. │ LateStr. │ Step     │
        /// ├──────────┼────────┼───────────┼──────────┼──────────┤
        /// │   0%     │  1.00  │   1.00    │   1.00   │   1.00   │
        /// │  25%     │  0.75  │   0.56    │   0.94   │   0.75   │
        /// │  50%     │  0.50  │   0.25    │   0.75   │   0.50   │
        /// │  75%     │  0.25  │   0.06    │   0.44   │   0.25   │
        /// │ 100%     │  0.00  │   0.00    │   0.00   │   0.00   │
        /// └──────────┴────────┴───────────┴──────────┴──────────┘
        /// 
        /// 适用场景建议：
        /// - Linear: 通用场景、需要精确分阶段的功能性效果
        /// - EarlyStrong: 护盾充能、持久Buff、前期需要满效果的增益
        /// - LateStrong: 药效衰退、中毒扩散、前期就明显减弱的效果
        /// - Step: 离散阶段效果、需要明确"关卡感"的状态转换
        /// </summary>
        public SeveritySyncCurve syncCurveType = SeveritySyncCurve.Linear;

        public HediffCompProperties_TemporaryDuration()
        {
            this.compClass = typeof(HediffComp_TemporaryDuration);
        }
    }

    /// <summary>
    /// 消失模式枚举
    /// 定义Hediff过期时的行为方式
    /// </summary>
    public enum DisappearMode
    {
        /// <summary>立即移除：到期瞬间删除Hediff</summary>
        InstantRemove,

        /// <summary>逐渐衰减：随时间线性降低严重度</summary>
        DecaySeverity,

        /// <summary>阶梯衰减：分阶段加速衰减（25%/50%/75%/100%时加速）</summary>
        StagedDecay,

        /// <summary>暂停后移除：先大幅降低效果强度，最后移除</summary>
        PauseThenRemove
    }

    /// <summary>
    /// 严重度同步曲线枚举
    /// 定义 syncSeverityToProgress 启用时严重度随时间进度的变化曲线
    /// </summary>
    public enum SeveritySyncCurve
    {
        /// <summary>
        /// 线性：severity = 1 - progress
        /// 匀速下降，每10%时间减少0.1严重度
        /// 适合通用场景和需要精确分阶段的功能性效果
        /// </summary>
        Linear,

        /// <summary>
        /// 前强后弱：severity = (1-progress)²
        /// 前75%时间保持较高严重度（>50%），最后25%骤降
        /// 适合护盾充能、持久Buff、前期需要满效果的场景
        /// </summary>
        EarlyStrong,

        /// <summary>
        /// 前弱后强：severity = 1 - progress²
        /// 前25%就降到约94%，前期快速下降后期趋缓
        /// 适合药效衰退、中毒扩散、前期明显减弱的效果
        /// </summary>
        LateStrong,

        /// <summary>
        /// 阶梯式：分4段恒定值 (1.0→0.75→0.5→0.25→0.0)
        /// 每25%时间切换一次严重度等级，产生明确的"关卡感"
        /// 适合离散阶段效果、需要明确状态转换的场景
        /// </summary>
        Step
    }
}
