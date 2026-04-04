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

        public override string Label => "殖民地特性检测";

        public override string Description => "检测殖民地中是否存在拥有指定特性的角色";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        public override bool OnlyColonists => true;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            if (RequiredTraitDefNames == null || RequiredTraitDefNames.Count == 0)
                return false;

            HashSet<string> foundTraits = new HashSet<string>();

            foreach (var pawnInColony in context.Pawn.Map.mapPawns.FreeColonists)
            {
                if (pawnInColony?.story?.traits?.allTraits == null)
                    continue;

                foreach (var trait in pawnInColony.story.traits.allTraits)
                {
                    if (RequiredTraitDefNames.Contains(trait.def.defName))
                    {
                        foundTraits.Add(trait.def.defName);

                        if (!RequireAll)
                        {
                            context.ResultDetail = $"殖民地拥有特性: {trait.def.label}";
                            return true;
                        }
                    }
                }
            }

            if (RequireAll && foundTraits.Count == RequiredTraitDefNames.Count)
            {
                context.ResultDetail = "殖民地拥有所有要求的特性";
                return true;
            }

            return false;
        }
    }
}
