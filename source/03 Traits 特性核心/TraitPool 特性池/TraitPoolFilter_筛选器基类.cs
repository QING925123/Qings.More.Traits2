using RimWorld;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 筛选器基类
    ///
    /// 约定：Matches 只允许看「特性定义 + 等级数据」，**绝对不许碰 Pawn**。
    /// 一旦某个筛选器开始依赖角色状态，池的结果就无法全局缓存，
    /// 而且会让「这个池里有哪些特性」这类 UI 展示变得不可判定。
    /// 角色相关的门槛一律走 TraitPoolPawnFit。
    ///
    /// XML 里通过 &lt;li Class="具体子类全名"&gt; 实例化，写法与原版 StatPart / ScenPart 一致。
    /// </summary>
    public abstract class TraitPoolFilter
    {
        /// <summary>
        /// 判断某个 (特性, 等级) 是否通过本筛选器。
        /// </summary>
        /// <param name="def">特性定义，调用方保证非空</param>
        /// <param name="data">等级数据，调用方保证非空</param>
        public abstract bool Matches(TraitDef def, TraitDegreeData data);

        /// <summary>
        /// 调试用的一行描述，写进日志帮助定位「为什么这个特性没进池」。
        /// 子类按需覆写。
        /// </summary>
        public virtual string DebugLabel => GetType().Name;
    }
}
