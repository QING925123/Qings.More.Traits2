using Verse;

namespace QING_Traits.Hediffs
{
    /// <summary>
    /// 动态触发器包装器Hediff - 为DynamicTrigger组件提供CurStageIndex拦截能力
    ///
    /// 设计原理：
    /// 原版的CurStageIndex是Hediff的虚方法，HediffComp无法直接重写。
    /// 因此创建这个轻量级包装器Hediff类，在CurStageIndex中
    /// 查找DynamicTrigger组件并使用其计算结果。
    ///
    /// 使用方式：
    /// 在XML中将hediffClass指定为本类即可：
    /// <hediffClass>QING_Traits.Hediffs.QING_HediffWithDynamicTrigger</hediffClass>
    ///
    /// 本类继承自HediffWithComps，完全兼容原版的HediffComp系统，
    /// 可以同时使用其他HediffComp组件（如HediffComp_Disappears等）。
    ///
    /// 当没有DynamicTrigger组件时，本类退化为普通的HediffWithComps，
    /// 使用原版的CurStageIndex计算逻辑，完全向后兼容。
    ///
    /// 完整XML示例：
    /// <HediffDef ParentName="Base_Hediff">
    ///     <defName>QING_WenTunSlowWork</defName>
    ///     <hediffClass>QING_Traits.Hediffs.QING_HediffWithDynamicTrigger</hediffClass>
    ///     <label>温吞-被动抵抗</label>
    ///     <initialSeverity>0.5</initialSeverity>
    ///     <comps>
    ///         <li Class="QING_Traits.QING_HediffCompProperties_DynamicTrigger">
    ///             <triggerType>PlayerForced</triggerType>
    ///             <effectDurationTicks>2500</effectDurationTicks>
    ///             <linkedTraitDefName>QING_WT</linkedTraitDefName>
    ///         </li>
    ///     </comps>
    ///     <stages>
    ///         <li><label>normal</label><becomeVisible>false</becomeVisible></li>
    ///         <li>
    ///             <label>slow</label>
    ///             <becomeVisible>false</becomeVisible>
    ///             <statFactors><WorkSpeedGlobal>0.65</WorkSpeedGlobal></statFactors>
    ///         </li>
    ///     </stages>
    /// </HediffDef>
    /// </summary>
    public class QING_HediffWithDynamicTrigger : HediffWithComps
    {
        /// <summary>
        /// 缓存的DynamicTrigger组件引用
        /// 避免每次访问CurStageIndex时都遍历comps列表
        /// </summary>
        private QING_HediffComp_DynamicTrigger cachedDynamicTrigger;

        /// <summary>
        /// 是否已尝试缓存过组件
        /// </summary>
        private bool hasSearchedForComp = false;

        /// <summary>
        /// 重写CurStageIndex - 核心拦截点
        ///
        /// 工作原理：
        /// 1. 首次调用时查找并缓存DynamicTrigger组件
        /// 2. 如果找到活跃的组件，返回其计算出的Stage索引
        /// 3. 如果没有组件或组件不活跃，使用原版逻辑
        ///
        /// 性能说明：
        /// - 首次调用：O(n)遍历comps（n通常<5）
        /// - 后续调用：O(1)直接访问缓存
        /// - CalculatedStageIndex内部也是O(1)
        /// - 总体：高频调用安全，无GC分配
        /// </summary>
        public override int CurStageIndex
        {
            get
            {
                // 懒加载：首次访问时查找并缓存组件
                if (!hasSearchedForComp)
                {
                    cachedDynamicTrigger = this.TryGetComp<QING_HediffComp_DynamicTrigger>();
                    hasSearchedForComp = true;
                }

                // 如果有活跃的DynamicTrigger组件，使用其计算结果
                if (cachedDynamicTrigger != null && cachedDynamicTrigger.IsActive)
                {
                    return cachedDynamicTrigger.CalculatedStageIndex;
                }

                // 没有组件或组件不活跃，使用原版逻辑
                return base.CurStageIndex;
            }
        }

        /// <summary>
        /// 重写PostAdd - 确保组件初始化顺序正确
        /// </summary>
        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);

            // 重置缓存，确保组件引用在添加后重新查找
            hasSearchedForComp = false;
            cachedDynamicTrigger = null;
        }

        /// <summary>
        /// 重写ExposeData - 序列化支持
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            // 存档加载后重置缓存
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                hasSearchedForComp = false;
                cachedDynamicTrigger = null;
            }
        }
    }
}
