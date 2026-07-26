using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 服装品质心情工作器
    /// 计算Pawn穿着服装的平均品质，返回对应的阶段索引。
    /// 阶段与品质的对应关系（统一约定）：
    ///   阶段0 = 裸体
    ///   阶段1 = 极差 (Awful)
    ///   阶段2 = 劣质 (Poor)
    ///   阶段3 = 普通 (Normal)
    ///   阶段4 = 良好 (Good)
    ///   阶段5 = 优秀 (Excellent)
    ///   阶段6 = 精品 (Masterwork)
    ///   阶段7 = 传说 (Legendary)
    /// 
    /// 具体每个阶段的心情效果、显示文案由 ThoughtDef XML 配置决定，
    /// Worker 只负责计算品质阶段，不绑定任何具体特性的业务逻辑。
    /// </summary>
    public class ThoughtWorker_ApparelQualityMood : ThoughtWorker
    {
        /// <summary>
        /// 获取当前心情状态
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 基础检查
            if (p == null || !p.IsColonist)
                return ThoughtState.Inactive;

            if (p.apparel == null)
                return ThoughtState.Inactive;

            // 计算服装品质对应的阶段
            int stage = GetApparelQualityStage(p);

            return ThoughtState.ActiveAtStage(stage);
        }

        /// <summary>
        /// 计算服装品质对应的阶段索引（0~7）
        /// 0=裸体, 1=极差, 2=劣质, 3=普通, 4=良好, 5=优秀, 6=精品, 7=传说
        /// </summary>
        private int GetApparelQualityStage(Pawn p)
        {
            var wornApparel = p.apparel.WornApparel;

            // 裸体 → 阶段0
            if (wornApparel == null || wornApparel.Count == 0)
                return 0;

            int validCount = 0;
            int totalQuality = 0;

            for (int i = 0; i < wornApparel.Count; i++)
            {
                Apparel apparel = wornApparel[i];
                if (apparel == null)
                    continue;

                // 只计算有品质的服装
                if (apparel.TryGetQuality(out QualityCategory quality))
                {
                    validCount++;
                    totalQuality += (int)quality;
                }
            }

            // 没有有品质的服装，视为普通 → 阶段3
            if (validCount == 0)
                return (int)QualityCategory.Normal + 1;

            // 计算平均品质并四舍五入
            float averageQuality = (float)totalQuality / validCount;
            int qualityIndex = (int)System.Math.Round(averageQuality);

            // 确保在 0~6 范围内
            if (qualityIndex < 0) qualityIndex = 0;
            if (qualityIndex > 6) qualityIndex = 6;

            // 品质索引 0~6 → 阶段 1~7
            return qualityIndex + 1;
        }
    }
}
