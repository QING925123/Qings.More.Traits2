using Verse;

namespace QING_Traits.Hediffs
{
    /// <summary>
    /// 动态触发器包装器Hediff - 为DynamicTrigger组件提供CurStageIndex拦截能力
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
