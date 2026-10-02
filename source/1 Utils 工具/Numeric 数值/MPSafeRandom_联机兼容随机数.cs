using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 联机模组兼容随机数工具类
    /// 提供确定性随机数生成，确保联机环境下所有客户端产生相同的随机结果
    /// 
    /// 核心原理：
    /// - 使用游戏Tick + PawnID + 上下文字符串作为种子
    /// - 相同条件下所有客户端会生成相同的随机数序列
    /// - 解决联机模式下 Rand.Value/Rand.Range 导致的不同步问题
    /// </summary>
    public static class MPSafeRandom
    {
        /// <summary>
        /// 生成确定性随机浮点数 (0.0 ~ 1.0)
        /// 用于替换 Rand.Value，确保联机同步
        /// </summary>
        /// <param name="pawn">关联的角色（用于生成确定性种子）</param>
        /// <param name="context">调用上下文标识（区分不同调用位置）</param>
        /// <returns>0.0 到 1.0 之间的随机浮点数</returns>
        public static float Value(Pawn pawn, string context = "")
        {
            int seed = GenerateSeed(pawn, context);
            var rng = new Random(seed);
            return (float)rng.NextDouble();
        }

        /// <summary>
        /// 生成确定性随机整数范围 [min, max)
        /// 用于替换 Rand.Range(min, max)，确保联机同步
        /// </summary>
        /// <param name="min">最小值（包含）</param>
        /// <param name="max">最大值（不包含）</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <returns>范围内的随机整数</returns>
        public static int Range(int min, int max, Pawn pawn, string context = "")
        {
            if (max <= min) return min;
            int seed = GenerateSeed(pawn, context);
            var rng = new Random(seed);
            return rng.Next(min, max);
        }

        /// <summary>
        /// 生成确定性随机浮点数范围 [min, max]
        /// 用于替换 Rand.Range(float, float)，确保联机同步
        /// </summary>
        /// <param name="min">最小值</param>
        /// <param name="max">最大值</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <returns>范围内的随机浮点数</returns>
        public static float Range(float min, float max, Pawn pawn, string context = "")
        {
            if (max <= min) return min;
            int seed = GenerateSeed(pawn, context);
            var rng = new Random(seed);
            return min + (float)rng.NextDouble() * (max - min);
        }

        /// <summary>
        /// 生成确定性随机整数范围 [min, max]（包含两端）
        /// 用于替换 Rand.RangeInclusive，确保联机同步
        /// </summary>
        /// <param name="min">最小值（包含）</param>
        /// <param name="max">最大值（包含）</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <returns>范围内的随机整数</returns>
        public static int RangeInclusive(int min, int max, Pawn pawn, string context = "")
        {
            if (max <= min) return min;
            int seed = GenerateSeed(pawn, context);
            var rng = new Random(seed);
            return rng.Next(min, max + 1);
        }

        /// <summary>
        /// 确定性概率判断
        /// 用于替换 Rand.Chance(chance)，确保联机同步
        /// </summary>
        /// <param name="chance">触发概率 (0.0 ~ 1.0)</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <returns>是否触发成功</returns>
        public static bool Chance(float chance, Pawn pawn, string context = "")
        {
            if (chance >= 1f) return true;
            if (chance <= 0f) return false;
            return Value(pawn, context) < chance;
        }

        /// <summary>
        /// 确定性 MTB 事件判断
        /// 用于替换 Rand.MTBEventOccurs，确保联机同步
        /// </summary>
        /// <param name="mtb">平均发生时间（Ticks）</param>
        /// <param name="ticksPerInterval">检查间隔（Ticks）</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <returns>是否触发事件</returns>
        public static bool MTBEventOccurs(double mtb, float ticksPerInterval, Pawn pawn, string context = "")
        {
            if (mtb <= 0) return false;
            double chance = ticksPerInterval / mtb * 60000.0; // 转换为日概率
            return Chance((float)Math.Min(chance, 1.0), pawn, context + "_MTB");
        }

        /// <summary>
        /// 根据权重列表确定性选择一个索引
        /// 用于需要根据权重随机选择的场景
        /// </summary>
        /// <param name="weights">权重列表</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <returns>选中的索引</returns>
        public static int SelectByWeight(float[] weights, Pawn pawn, string context = "")
        {
            if (weights == null || weights.Length == 0) return -1;

            float totalWeight = 0f;
            foreach (var w in weights)
                totalWeight += w;

            if (totalWeight <= 0f) return 0;

            float randomValue = Value(pawn, context) * totalWeight;
            float currentWeight = 0f;

            for (int i = 0; i < weights.Length; i++)
            {
                currentWeight += weights[i];
                if (randomValue <= currentWeight)
                    return i;
            }

            return weights.Length - 1;
        }

        /// <summary>
        /// 从列表中确定性随机选择一个元素
        /// 用于替换 .RandomElement()，确保联机同步
        /// </summary>
        /// <typeparam name="T">列表元素类型</typeparam>
        /// <param name="list">源列表</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <returns>随机选中的元素，列表为空时返回默认值</returns>
        public static T SelectFromList<T>(IEnumerable<T> list, Pawn pawn, string context = "")
        {
            if (list == null) return default;
            var arrayList = list as IList<T> ?? [.. list];
            if (arrayList.Count == 0) return default;
            if (arrayList.Count == 1) return arrayList[0];
            int index = Range(0, arrayList.Count, pawn, context);
            return arrayList[index];
        }

        /// <summary>
        /// 从列表中按权重确定性随机选择一个元素
        /// 用于替换 .RandomElementByWeight()，确保联机同步
        /// </summary>
        /// <typeparam name="T">列表元素类型</typeparam>
        /// <param name="list">源列表</param>
        /// <param name="weightFunc">权重计算函数</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <returns>按权重随机选中的元素</returns>
        public static T SelectFromListByWeight<T>(IEnumerable<T> list, Func<T, float> weightFunc, Pawn pawn, string context = "")
        {
            if (list == null || weightFunc == null) return default;
            var arrayList = list.ToList();
            if (arrayList.Count == 0) return default;
            if (arrayList.Count == 1) return arrayList[0];

            // 计算总权重并构建累计权重数组
            float totalWeight = 0f;
            var weights = new float[arrayList.Count];
            for (int i = 0; i < arrayList.Count; i++)
            {
                weights[i] = Math.Max(0f, weightFunc(arrayList[i]));
                totalWeight += weights[i];
            }

            if (totalWeight <= 0f) return arrayList[0];

            // 使用确定性随机数在总权重范围内选取
            float randomValue = Value(pawn, context) * totalWeight;
            float currentWeight = 0f;

            for (int i = 0; i < arrayList.Count; i++)
            {
                currentWeight += weights[i];
                if (randomValue <= currentWeight)
                    return arrayList[i];
            }

            return arrayList[arrayList.Count - 1];
        }

        #region 私有方法

        /// <summary>
        /// P0修复：跨进程稳定的字符串哈希方法（替代string.GetHashCode，后者在不同进程/平台/启动间可能不同）
        /// 参考MP-Race-Compatibility-Plus的DeterministicStringHash实现
        /// </summary>
        private static int DeterministicStringHash(string value)
        {
            if (string.IsNullOrEmpty(value)) return 0;
            int hash = 0;
            unchecked
            {
                for (int i = 0; i < value.Length; i++)
                    hash = Gen.HashCombineInt(hash, value[i]); // 使用RimWorld的Gen.HashCombineInt保证跨端一致
            }
            return hash;
        }

        /// <summary>
        /// 生成确定性种子
        /// 组合：当前Tick + PawnID + 上下文哈希
        /// 确保相同条件下的结果一致性
        /// </summary>
        private static int GenerateSeed(Pawn pawn, string context)
        {
            unchecked
            {
                // 使用当前游戏Tick作为基础（int本身的GetHashCode就是它自己，直接用值更干净）
                int hash = GenTicks.TicksGame;

                // 混入Pawn的ID（如果存在）
                if (pawn != null)
                {
                    hash = hash * 31 + pawn.thingIDNumber;
                }

                // 混入上下文字符串（区分不同调用点）—— P0修复：使用跨进程稳定哈希
                if (!string.IsNullOrEmpty(context))
                {
                    hash = hash * 31 + DeterministicStringHash(context);
                }

                // 确保种子不为0（System.Random(0)会产生固定序列）
                if (hash == 0) hash = 42;

                return Math.Abs(hash);
            }
        }

        #endregion
    }
}
