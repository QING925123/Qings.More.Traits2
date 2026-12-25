using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QING_Traits.Utilities;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;
using HarmonyLib;

namespace QING_Traits
{
    public partial class Qing_ModSettings
    {
        #region 特性概率系统方法

        /// <summary>
        /// 更新概率分布，确保所有概率之和为1
        /// </summary>
        public void UpdateProbabilities()
        {
            UpdateProbabilities(TraitProbabilities, minTraitSlots, maxTraitSlots);
            UpdateProbabilities(ChildrenTraitProbabilities, ChildrenTraitsMin, ChildrenTraitsMax);
            UpdateProbabilities(BabyTraitProbabilities, BabyTraitsMin, BabyTraitsMax);
        }

        /// <summary>
        /// 更新指定概率字典的分布
        /// </summary>
        private void UpdateProbabilities(Dictionary<int, float> probabilities, int min, int max)
        {
            // 如果字典为空，初始化并平均分配概率
            if (probabilities.Count == 0)
            {
                float equalProb = 1f / (max - min + 1);
                for (int i = min; i <= max; i++)
                {
                    probabilities[i] = equalProb;
                }
            }

            // 确保所有概率之和为1
            NormalizeProbabilities(probabilities);
        }

        /// <summary>
        /// 归一化概率，确保总和为1
        /// </summary>
        public void NormalizeProbabilities(Dictionary<int, float> probabilities)
        {
            if (probabilities.Count == 0) return;

            float total = probabilities.Sum(kvp => kvp.Value);
            if (total <= 0f)
            {
                // 如果总和为0或负数，重新平均分配
                float equalProb = 1f / probabilities.Count;
                foreach (int key in probabilities.Keys.ToList())
                {
                    probabilities[key] = equalProb;
                }
            }
            else
            {
                // 归一化所有概率
                foreach (int key in probabilities.Keys.ToList())
                {
                    probabilities[key] /= total;
                }
            }
        }

        /// <summary>
        /// 根据概率分布选择特性数量
        /// 联机兼容：内部随机全部改为确定性随机（MPSafeRandom），种子绑定正在生成的角色。
        /// </summary>
        /// <param name="age">角色年龄</param>
        /// <param name="pawn">正在生成的角色（可选）；传入后同 tick 内多次抽取也不会退化为同值</param>
        public int PickTraitCount(int age, Pawn pawn = null)
        {
            int min, max;
            Dictionary<int, float> probabilities;

            // 根据年龄选择对应的设置
            if (ModDetectionUtility.IsBiotechActive)
            {
                if (age < 1)
                {
                    // 婴儿：固定生成数量，无波动
                    if (!NoTraitsForBabies) return 0;
                    return BabyTraitsMin;
                }
                else if (age >= 1 && age < 13)
                {
                    // 儿童：固定生成数量，无波动
                    if (!NoTraitsForChildren) return 0;
                    return ChildrenTraitsMin;
                }
                else
                {
                    // 成人
                    min = minTraitSlots;
                    max = maxTraitSlots;
                    probabilities = TraitProbabilities;
                }
            }
            else
            {
                // 没有Biotech DLC，只使用成人设置
                min = minTraitSlots;
                max = maxTraitSlots;
                probabilities = TraitProbabilities;
            }

            // 确保最小值和最大值的有效性
            min = Math.Max(0, min);
            max = Math.Max(min, max);
            max = Math.Min(10, max); // 限制最大特性数为10

            // 如果禁用权重系统，使用简单随机
            if (!EnableTraitWeightSystem)
            {
                // 联机兼容：替换 Rand.RangeInclusive
                return MPSafeRandom.RangeInclusive(min, max, pawn, "PickTraitCountUnweighted");
            }

            // 更新概率分布
            UpdateProbabilities(probabilities, min, max);

            // 过滤出在min和max范围内且概率>0的项
            var validProbabilities = probabilities
                .Where(kvp => kvp.Key >= min && kvp.Key <= max && kvp.Value > 0f)
                .OrderBy(kvp => kvp.Key)
                .ToList();

            if (validProbabilities.Count == 0)
            {
                // 如果没有有效概率项（全部设为0或超出范围），回退到均匀随机
                // 联机兼容：替换 Rand.RangeInclusive（context 与上面分支区分开）
                return MPSafeRandom.RangeInclusive(min, max, pawn, "PickTraitCountNoValidProb");
            }

            // 使用权重随机选择特性数量
            // 联机兼容：替换 Rand.Value
            float randomValue = MPSafeRandom.Value(pawn, "PickTraitCountWeighted");
            float cumulativeProbability = 0f;

            foreach (var kvp in validProbabilities)
            {
                cumulativeProbability += kvp.Value;
                if (randomValue < cumulativeProbability)
                {
                    return kvp.Key;
                }
            }

            // 兜底返回最大值
            return validProbabilities.Last().Key;
        }

        #endregion
    }
}
