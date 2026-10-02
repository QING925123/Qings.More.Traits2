using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn殖民地特性检测器
    /// 检测殖民地中是否存在拥有指定特性的角色
    /// 对应 HediffApplicationConfig.requiredColonyTraits 条件
    /// </summary>
    public class PawnColonyTraitChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 要求的特性列表（defName形式）
        /// 只要殖民地中有任意角色拥有其中任意一个特性即通过检测
        /// </summary>
        public List<string> RequiredTraitDefNames { get; set; }

        /// <summary>
        /// 是否要求满足所有特性（默认false，满足任意一个即可）
        /// </summary>
        public bool RequireAll { get; set; } = false;

        public override string CheckerId => "PawnColonyTrait";

        public override string GetCacheKey()
        {
            string traitKey = RequiredTraitDefNames != null && RequiredTraitDefNames.Count > 0
                ? string.Join("_", RequiredTraitDefNames)
                : "none";
            return $"PawnColonyTrait_{RequireAll}_{traitKey}";
        }

        public override string Label => "殖民地特性检测";

        public override string Description => "检测殖民地中是否存在拥有指定特性的角色";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：殖民地特性变化需要实时响应，桥接方法已有60/180tick间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        public override bool OnlyColonists => true;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            if (RequiredTraitDefNames == null || RequiredTraitDefNames.Count == 0)
                return false;

            // 使用缓存系统优化：批量检查所有要求的特性
            var colonyTraits = QING_TraitCache.HasTraitsInColony([.. RequiredTraitDefNames]);

            if (!RequireAll)
            {
                // 满足任意一个即可
                foreach (var kvp in colonyTraits)
                {
                    if (kvp.Value)
                    {
                        context.ResultDetail = $"殖民地拥有特性: {kvp.Key}";
                        return true;
                    }
                }
                return false;
            }
            else
            {
                // 需要满足所有
                bool allFound = colonyTraits.Values.All(v => v);
                if (allFound)
                {
                    context.ResultDetail = "殖民地拥有所有要求的特性";
                }
                else
                {
                    var missingTraits = colonyTraits.Where(kvp => !kvp.Value).Select(kvp => kvp.Key);
                    context.ResultDetail = $"殖民地缺少特性: {string.Join(", ", missingTraits)}";
                }
                return allFound;
            }
        }
    }
}
