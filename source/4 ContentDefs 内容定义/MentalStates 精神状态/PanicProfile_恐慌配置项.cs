namespace QING_Traits.MentalStates
{
    /// <summary>
    /// 一种恐慌的完整配置。
    ///
    /// 【设计意图】
    /// 把「怕什么、怕多远、需要哪个特性、多久才缓过来」这些差异全部抽成纯数据，
    /// 统一的状态类与工作器类只负责读这份数据来跑流程。
    /// 这样一来，新增一种恐慌 = 往 PanicProfileRegistry 里追加一个实例，
    /// 不需要再复制任何一份逻辑代码，也不会出现「改了 State 忘了改 Worker」的情况。
    /// </summary>
    public sealed class PanicProfile
    {
        /// <summary>
        /// 关联的 MentalStateDef 的 defName。
        /// 三个旧恐慌各自独占一个 Def；未来新增的恐慌统一挂到 QING_CommonPanic 上，
        /// 因此这里允许出现重复值，取值时由注册表按「角色身上真有的那个特性」进一步筛选。
        /// </summary>
        public string DefName;

        /// <summary>
        /// 触发本恐慌所需的特性 defName。
        /// 这是区分「同一个 Def 下多种恐慌」的关键字段，也是本配置的身份标识。
        /// </summary>
        public string TraitDefName;

        /// <summary>本恐慌关注的威胁类型，决定调用 PanicThreatDetector 里的哪一路检测。</summary>
        public PanicThreatKind ThreatKind;

        /// <summary>威胁检测半径（单位：格）。</summary>
        public float Radius = 10f;

        /// <summary>
        /// 威胁消失后需要静置多少 tick 才允许恢复。
        /// 刻意不读 def.minTicksBeforeRecovery —— 这样多个恐慌共用一个 Def 时也能各用各的时长，
        /// 同时也不必为了调一个数字去动 XML。
        /// </summary>
        public int MinTicksBeforeRecovery = 100;

        /// <summary>
        /// 联机兼容随机数的上下文标识。
        /// MPSafeRandom 会把这个字符串掺进随机种子，不同恐慌必须用不同字符串，
        /// 否则几路随机会共用同一条随机序列，导致表现异常。
        /// </summary>
        public string MpContext;

        /// <summary>日志与调试用的可读名称，不参与任何游戏逻辑。</summary>
        public string DebugLabel;
    }
}
