using System;
using System.Collections.Generic;
using QING_Traits.Utilities;
using Verse;

namespace QING_Traits
{
    public partial class Qing_ModSettings
    {
        // 仅在首次编辑或重置时铺设等权值。缩放区间时保留隐藏档，生成角色不回写设置。
        public void UpdateProbabilities()
        {
            TraitProbabilities ??= [];
            if (TraitProbabilities.Count == 0) NormalizeProbabilities(TraitProbabilities);
        }

        public void NormalizeProbabilities(Dictionary<int, float> probabilities)
        {
            var range = new CountDistribution(probabilities, minTraitSlots, maxTraitSlots);
            // 总和已固定，每档只读取自己的原值。区间外的配置不随本次归一化变化。
            for (int i = range.Min; i <= range.Max; i++)
                probabilities[i] = range.Chance(i);
        }

        internal CountDistribution AdultDistribution => new(TraitProbabilities, minTraitSlots, maxTraitSlots);

        /// <summary>单次预览或抽取使用的区间。只统计有限正权重，按数量升序遍历，避免依赖字典顺序。</summary>
        internal readonly struct CountDistribution
        {
            private readonly Dictionary<int, float> weights;
            internal readonly int Min, Max;
            internal readonly double Total, Mean;

            internal CountDistribution(Dictionary<int, float> weights, int min, int max)
            {
                this.weights = weights;
                Min = Math.Clamp(min, 0, 10);
                Max = Math.Clamp(max, Min, 10);
                Total = Mean = 0;
                double sum = 0;
                for (int i = Min; i <= Max; i++)
                {
                    double weight = Weight(i);
                    Total += weight;
                    sum += weight * i;
                }
                Mean = Total > 0 ? sum / Total : (Min + Max) / 2d;
            }

            internal float Weight(int slot) =>
                weights != null && weights.TryGetValue(slot, out float w) && float.IsFinite(w) && w > 0 ? w : 0f;

            internal float Chance(int slot) => slot < Min || slot > Max ? 0f :
                Total > 0 ? (float)(Weight(slot) / Total) : 1f / (Max - Min + 1);

            internal int Pick(Pawn pawn)
            {
                if (Total <= 0)
                    return MPSafeRandom.RangeInclusive(Min, Max, pawn, "PickTraitCountNoValidProb");

                double roll = MPSafeRandom.Value(pawn, "PickTraitCountWeighted") * Total;
                double cumulative = 0;
                int last = Min;
                for (int i = Min; i <= Max; i++)
                {
                    float weight = Weight(i);
                    if (weight <= 0) continue;
                    last = i;
                    cumulative += weight;
                    if (roll < cumulative) return i;
                }
                return last; // 浮点数舍入到上界时仍只落在正权重档。
            }
        }

        public int PickTraitCount(int age, Pawn pawn = null)
        {
            if (ModDetectionUtility.IsBiotechActive)
            {
                if (age < 1) return NoTraitsForBabies ? Math.Clamp(BabyTraitsMin, 0, 5) : 0;
                if (age < 13) return NoTraitsForChildren ? Math.Clamp(ChildrenTraitsMin, 0, 8) : 0;
            }

            if (EnableTraitWeightSystem) return AdultDistribution.Pick(pawn);
            int min = Math.Clamp(minTraitSlots, 0, 10);
            return MPSafeRandom.RangeInclusive(min, Math.Clamp(maxTraitSlots, min, 10), pawn, "PickTraitCountUnweighted");
        }
    }
}
