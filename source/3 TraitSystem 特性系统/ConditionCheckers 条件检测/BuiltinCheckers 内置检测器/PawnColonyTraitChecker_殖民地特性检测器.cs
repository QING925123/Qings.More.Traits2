using System.Collections.Generic;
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

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：殖民地特性变化需要实时响应，桥接方法已有60/180tick间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        // 殖民地缓存已按特性共享。二次按 Pawn 缓存会掩盖同一 tick 的增删。
        protected override bool UseTickCache => false;

        public override bool OnlyColonists => true;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            if (RequiredTraitDefNames == null || RequiredTraitDefNames.Count == 0)
                return false;

            foreach (string name in RequiredTraitDefNames)
            {
                if (string.IsNullOrEmpty(name)) continue;
                bool exists = QING_TraitCache.HasTraitInColony(name);
                if (exists != RequireAll) return exists;
            }
            return RequireAll;
        }
    }
}
