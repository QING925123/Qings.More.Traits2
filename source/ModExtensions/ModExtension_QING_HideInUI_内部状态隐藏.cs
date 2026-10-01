using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 内部状态隐藏扩展 —— 挂在 HediffDef 上，把「纯记账用」的 Hediff 从健康面板里藏起来
    ///
    /// 【设计意图】
    /// 有些 Hediff 只是内部记账（例如记录某个特性的隐藏计数器、临时状态标记），
    /// 它们不应该出现在小人的健康面板里，否则会污染玩家的阅读体验。
    /// 原版只有 HediffDef.hidden 一个总开关，粒度太粗（会连带影响其它逻辑），
    /// 本扩展提供一个「只针对健康面板」的独立开关，由 Patch_隐藏内部健康状态 实现。
    ///
    /// 【影响范围（刻意收窄）】
    ///   - 只重写 Hediff.Visible 的返回值 → 只影响健康面板 / 健康标签的显示
    ///   - 不改动 hediff 的实际逻辑、属性计算、存档数据
    ///   - 不隐藏 Gizmo、不影响战斗与属性计算
    ///
    /// 【使用方式】
    /// <modExtensions>
    ///   <li Class="QING_Traits.ModExtension_QING_HideInUI">
    ///     <hideInHealthCard>true</hideInHealthCard>
    ///   </li>
    /// </modExtensions>
    ///
    /// 【注意】本扩展默认不挂在任何现有 HediffDef 上，
    /// 因此开启本功能后，现有行为完全不变，需要时再逐个 def 手动挂载。
    /// </summary>
    public class ModExtension_QING_HideInUI : DefModExtension
    {
        /// <summary>
        /// 是否在健康面板中隐藏本 Hediff（默认 true：挂了扩展就隐藏）。
        /// 设为 false 可临时关闭隐藏效果，便于调试排查。
        /// </summary>
        public bool hideInHealthCard = true;
    }
}
