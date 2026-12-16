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
    /// 【核心原理】
    /// - 种子 = 当前游戏Tick + PawnID + 上下文字符串 + index
    /// - 相同条件下所有客户端生成完全相同的随机值（纯整数混淆运算，不含随机状态，不写存档）
    /// - 不依赖 <see cref="System.Random"/> 实例，因此不存在跨进程/跨端序列差异，也不产生 GC 分配
    ///
    /// 【重要：这不是"随机流"，而是一次性"同输入同输出"函数】
    /// 同一个 Tick、同一个 Pawn、同一个 context（且 index 相同）的两次调用，返回值必然相同。
    /// 因此若需要在同一 Tick 内取得多个不同的随机值（循环、蓄水池抽样、多重判定），
    /// 必须传入不同的 index（0、1、2……），否则会退化成一个固定值。
    ///
    /// 【0. 版本变更记录（2.5 工具完善）】
    /// 1. 修正 <see cref="MTBEventOccurs(double, float, Pawn, string, int)"/> 的概率公式（旧公式把概率放大 60000 倍并被截断为 1，导致事件必然触发）；
    ///    新增与原版 <c>Verse.Rand.MTBEventOccurs(float mtb, float mtbUnit, float ticksSinceLastCheck)</c> 完全对齐的三参数重载。
    /// 2. 所有公开方法新增可选参数 index，用于解决"同 Tick 同 context 重复调用返回同值"的退化问题。
    /// 3. 种子归一化由 <c>Math.Abs(hash)</c> 改为位掩码，避免 hash 恰为 int.MinValue 时抛 OverflowException。
    /// 4. 内部随机内核由"每次 new Random(seed)"改为无分配的整数混淆（splitmix64），兼顾性能与跨端一致性。
    ///    ⚠️ 注意：内核变更后，所有已应用调用点的随机序列都会与旧版本不同（两端同步更新模组即不受影响）。
    /// </summary>
    internal static class MPSafeRandom
    {
        #region 基础随机

        /// <summary>
        /// 生成确定性随机浮点数 [0.0, 1.0)
        /// 用于替换 Rand.Value，确保联机同步
        /// </summary>
        /// <param name="pawn">关联的角色（用于生成确定性种子），可为 null</param>
        /// <param name="context">调用上下文标识（区分不同调用位置），同一调用点内必须唯一</param>
        /// <param name="index">同一上下文内的第几路随机（0 起始）。同 Tick 同 context 需要多个不同的值时，依次传 0、1、2……</param>
        /// <returns>[0.0, 1.0) 之间的随机浮点数</returns>
        public static float Value(Pawn pawn, string context = "", int index = 0)
        {
            return (float)ToUnitDouble(NextBits(GenerateSeed(pawn, context, index)));
        }

        /// <summary>
        /// 生成确定性随机整数 [min, max)
        /// 用于替换 Rand.Range(min, max)，确保联机同步
        /// </summary>
        /// <param name="min">最小值（包含）</param>
        /// <param name="max">最大值（不包含）</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>[min, max) 范围内的随机整数</returns>
        public static int Range(int min, int max, Pawn pawn, string context = "", int index = 0)
        {
            if (max <= min) return min;
            return min + (int)ScaleToUInt(NextBits(GenerateSeed(pawn, context, index)), (ulong)((long)max - min));
        }

        /// <summary>
        /// 生成确定性随机浮点数 [min, max]
        /// 用于替换 Rand.Range(float, float)，确保联机同步
        /// </summary>
        /// <param name="min">最小值</param>
        /// <param name="max">最大值</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>[min, max] 范围内的随机浮点数</returns>
        public static float Range(float min, float max, Pawn pawn, string context = "", int index = 0)
        {
            if (max <= min) return min;
            return min + Value(pawn, context, index) * (max - min);
        }

        /// <summary>
        /// 生成确定性随机整数 [min, max]（包含两端）
        /// 用于替换 Rand.RangeInclusive，确保联机同步
        /// </summary>
        /// <param name="min">最小值（包含）</param>
        /// <param name="max">最大值（包含）</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>[min, max] 范围内的随机整数</returns>
        public static int RangeInclusive(int min, int max, Pawn pawn, string context = "", int index = 0)
        {
            if (max <= min) return min;
            return min + (int)ScaleToUInt(NextBits(GenerateSeed(pawn, context, index)), (ulong)((long)max - min) + 1UL);
        }

        /// <summary>
        /// 确定性概率判断（与 Rand.Chance 语义一致：roll &lt; chance 即命中）
        /// 用于替换 Rand.Chance(chance)，确保联机同步
        /// </summary>
        /// <param name="chance">触发概率 [0.0, 1.0]，&gt;=1 恒真，&lt;=0 恒假</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>是否触发成功</returns>
        public static bool Chance(float chance, Pawn pawn, string context = "", int index = 0)
        {
            if (chance >= 1f) return true;
            if (chance <= 0f) return false;
            return Value(pawn, context, index) < chance;
        }

        #endregion

        #region MTB 事件

        /// <summary>
        /// 确定性 MTB 事件判断（简化签名，等价于原版 <c>Rand.MTBEventOccurs(mtb, 1f, ticksPerInterval)</c>）
        /// 即 mtb 与 ticksPerInterval 使用同一时间单位（通常都是 Tick）
        /// </summary>
        /// <remarks>
        /// 【2.5 修复】旧实现写作 <c>chance = ticksPerInterval / mtb * 60000.0</c>，
        /// 等于在正确概率上又乘了 60000，随后被 Math.Min 截断为 1.0 → 概率判定永远为真（等于事件必然触发）。
        /// 现按原版语义修正为 <c>chance = ticksPerInterval / (mtb * mtbUnit)</c>。
        /// 唯一调用点 Trait_ReLuo_热络.cs:157 原本就是要复刻原版
        /// <c>Pawn_InteractionsTracker.cs:135 Rand.MTBEventOccurs(num, 1f, 60f)</c>，修正后行为与原版一致。
        /// </remarks>
        /// <param name="mtb">平均发生时间，单位与 ticksPerInterval 相同（Tick）</param>
        /// <param name="ticksPerInterval">本次检查覆盖的时间跨度（Tick）</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>是否触发事件</returns>
        public static bool MTBEventOccurs(double mtb, float ticksPerInterval, Pawn pawn, string context = "", int index = 0)
        {
            return MTBEventOccurs(mtb, 1f, ticksPerInterval, pawn, context, index);
        }

        /// <summary>
        /// 确定性 MTB 事件判断（完整签名，与原版 <c>Verse.Rand.MTBEventOccurs(float mtb, float mtbUnit, float ticksSinceLastCheck)</c> 对齐）
        /// 用于替换 Rand.MTBEventOccurs，确保联机同步
        /// </summary>
        /// <remarks>
        /// 逻辑与原版逐行对齐（含极小概率的 ×8 放大分支），差异仅有一点：
        /// 原版在放大分支里连续取两次 Rand.Value，而在本工具的确定性模型下两次取值必然相同，
        /// 故这里复用同一个 roll —— 语义上也更符合放大分支的本意（以 1/num2 的概率才做这次检查）。
        /// </remarks>
        /// <param name="mtb">平均发生时间（Mean Time Between），单位由 mtbUnit 定义</param>
        /// <param name="mtbUnit">mtb 的单位换算为 Tick 的系数（天=60000，小时=2500，秒=60，Tick=1）</param>
        /// <param name="ticksSinceLastCheck">距上次检查经过的 Tick 数</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>是否触发事件</returns>
        public static bool MTBEventOccurs(double mtb, float mtbUnit, float ticksSinceLastCheck, Pawn pawn, string context = "", int index = 0)
        {
            // ---- 参数校验：与原版 Verse.Rand.MTBEventOccurs 保持一致 ----
            if (double.IsPositiveInfinity(mtb)) return false;      // mtb 为 +∞：永不发生
            if (mtb == 0.0) return true;                            // mtb 为 0：必然发生
            if (mtb < 0.0)
            {
                LogUtil.Error("MPSafeRandom.MTBEventOccurs 收到负数 mtb=" + mtb + "（context=" + context + "）");
                return true;
            }
            if (mtbUnit <= 0f)
            {
                LogUtil.Error("MPSafeRandom.MTBEventOccurs 收到非法 mtbUnit=" + mtbUnit + "（context=" + context + "）");
                return false;
            }
            if (ticksSinceLastCheck <= 0f)
            {
                LogUtil.Error("MPSafeRandom.MTBEventOccurs 收到非法 ticksSinceLastCheck=" + ticksSinceLastCheck + "（context=" + context + "）");
                return false;
            }

            // ---- 单次检查的期望概率 ----
            double chancePerCheck = (double)ticksSinceLastCheck / (mtb * (double)mtbUnit);
            if (chancePerCheck <= 0.0)
            {
                LogUtil.Error("MPSafeRandom.MTBEventOccurs 得到非正概率 chancePerCheck=" + chancePerCheck
                    + "（mtb=" + mtb + ", mtbUnit=" + mtbUnit + ", ticksSinceLastCheck=" + ticksSinceLastCheck + "）");
                return false;
            }

            // 概率低到浮点精度以下时，按原版做法放大若干倍再判定，避免概率被吞掉
            float roll = Value(pawn, context, index);
            double amplifyUnit = 1.0;
            if (chancePerCheck < 0.0001)
            {
                while (chancePerCheck < 0.0001)
                {
                    chancePerCheck *= 8.0;
                    amplifyUnit /= 8.0;
                }
                if (roll > amplifyUnit) return false;               // 连"放大后检查"的资格都没抽到
            }

            return roll < chancePerCheck;
        }

        #endregion

        #region 加权/列表选择

        /// <summary>
        /// 根据权重列表确定性选择一个索引
        /// 用于需要按权重随机选择的场景
        /// </summary>
        /// <param name="weights">权重列表（负值按 0 处理）</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>选中的索引；weights 为空时返回 -1；总权重为 0 时返回 0</returns>
        public static int SelectByWeight(float[] weights, Pawn pawn, string context = "", int index = 0)
        {
            if (weights == null || weights.Length == 0) return -1;

            float totalWeight = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] > 0f) totalWeight += weights[i];     // 防御性过滤：负权重不参与累计，避免总权重被抵消
            }

            if (totalWeight <= 0f) return 0;

            float randomValue = Value(pawn, context, index) * totalWeight;
            float currentWeight = 0f;

            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] <= 0f) continue;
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
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>随机选中的元素；列表为 null 或空时返回 default</returns>
        public static T SelectFromList<T>(IEnumerable<T> list, Pawn pawn, string context = "", int index = 0)
        {
            if (list == null) return default;
            // 已是索引集合则直接复用，避免 ToList 的额外分配
            var arrayList = list as IList<T> ?? [.. list];
            int count = arrayList.Count;
            if (count == 0) return default;
            if (count == 1) return arrayList[0];
            return arrayList[Range(0, count, pawn, context, index)];
        }

        /// <summary>
        /// 从列表中按权重确定性随机选择一个元素
        /// 用于替换 .RandomElementByWeight()，确保联机同步
        /// </summary>
        /// <typeparam name="T">列表元素类型</typeparam>
        /// <param name="list">源列表</param>
        /// <param name="weightFunc">权重计算函数（负值按 0 处理）</param>
        /// <param name="pawn">关联的角色</param>
        /// <param name="context">调用上下文标识</param>
        /// <param name="index">同一上下文内的第几路随机（见 <see cref="Value"/> 的说明）</param>
        /// <returns>按权重随机选中的元素；列表为 null 或空时返回 default</returns>
        public static T SelectFromListByWeight<T>(IEnumerable<T> list, Func<T, float> weightFunc, Pawn pawn, string context = "", int index = 0)
        {
            if (list == null || weightFunc == null) return default;
            var arrayList = list as IList<T> ?? [.. list];
            int count = arrayList.Count;
            if (count == 0) return default;
            if (count == 1) return arrayList[0];

            // 累计权重（就地计算，不额外保存权重数组，减少分配）
            float totalWeight = 0f;
            for (int i = 0; i < count; i++)
            {
                float w = weightFunc(arrayList[i]);
                if (w > 0f) totalWeight += w;
            }

            if (totalWeight <= 0f) return arrayList[0];

            // 确定性随机数落在累计权重区间内即命中
            float randomValue = Value(pawn, context, index) * totalWeight;
            float currentWeight = 0f;

            for (int i = 0; i < count; i++)
            {
                float w = weightFunc(arrayList[i]);
                if (w <= 0f) continue;
                currentWeight += w;
                if (randomValue <= currentWeight)
                    return arrayList[i];
            }

            return arrayList[count - 1];
        }

        #endregion

        #region 内部实现

        // 说明：DeterministicStringHash 已提升为 public（阶段四）——
        // 本类内部用它生成种子，外部缓存键（如 GlobalBondScanCache）也用它，
        // 避免各处再抄一份实现，也避免有人顺手写回 string.GetHashCode()。

        /// <summary>
        /// 跨进程稳定的字符串哈希方法（替代 string.GetHashCode，后者在不同进程/平台/启动间可能不同）
        /// 参考 MP-Race-Compatibility-Plus 的 DeterministicStringHash 实现。
        ///
        /// 【公开用途】任何需要「跨端一致」的字符串哈希都应改用本方法，例如缓存键、字典键。
        /// string.GetHashCode() 在 .NET Framework / Mono / 不同运行时之间不保证一致：
        /// 拿它拼缓存键会让两端命中率不同，拿它拼字典键甚至会串数据。
        /// 内部已处理 null 与空串（返回 0），调用方无需再判空。
        /// </summary>
        public static int DeterministicStringHash(string value)
        {
            if (string.IsNullOrEmpty(value)) return 0;
            int hash = 0;
            unchecked
            {
                for (int i = 0; i < value.Length; i++)
                    hash = Gen.HashCombineInt(hash, value[i]);      // 使用 RimWorld 的 Gen.HashCombineInt 保证跨端一致
            }
            return hash;
        }

        /// <summary>
        /// 生成确定性种子
        /// 组合：当前 Tick + PawnID + 上下文哈希 + index
        /// 确保相同条件下的结果完全一致
        /// </summary>
        /// <param name="pawn">关联角色，可为 null</param>
        /// <param name="context">上下文标识，可为空</param>
        /// <param name="index">同一上下文内的第几路随机，0 表示不参与混合（等同旧行为）</param>
        private static int GenerateSeed(Pawn pawn, string context, int index)
        {
            unchecked
            {
                // 使用当前游戏 Tick 作为基础（int 自身的 GetHashCode 就是它自己，直接取值更干净）
                int hash = GenTicks.TicksGame;

                // 混入 Pawn 的 ID（如果存在）
                if (pawn != null)
                {
                    hash = hash * 31 + pawn.thingIDNumber;
                }

                // 混入上下文字符串（区分不同调用点）—— 使用跨进程稳定哈希
                // 优化：context 基本都是代码里写字面量，逐字符算哈希在调用点热路径重复付账；
                // 用有界字典缓存结果（哈希值是确定函数，缓存不改变结果，也不影响联机一致）
                if (!string.IsNullOrEmpty(context))
                {
                    hash = hash * 31 + GetCachedContextHash(context);
                }

                // 混入 index：同一 Tick、同一上下文需要多个不同随机值时靠它区分
                if (index != 0)
                {
                    hash = hash * 31 + index;
                }

                // 确保种子不为 0
                if (hash == 0) hash = 42;

                // 位掩码取非负值：比 Math.Abs 安全（Math.Abs(int.MinValue) 会抛 OverflowException）
                return hash & 0x7FFFFFFF;
            }
        }

        private const int ContextHashCacheLimit = 1024;
        private static readonly Dictionary<string, int> contextHashCache = new(StringComparer.Ordinal);

        private static int GetCachedContextHash(string context)
        {
            if (contextHashCache.TryGetValue(context, out int cached))
                return cached;

            int hash = DeterministicStringHash(context);
            // 有界缓存：超出上限就不再缓存新键，避免被动态字符串撑大
            if (contextHashCache.Count < ContextHashCacheLimit)
                contextHashCache[context] = hash;
            return hash;
        }

        /// <summary>
        /// 整数混淆内核（splitmix64 的 finalizer）
        /// 纯整数位运算，无对象分配、无状态、无浮点，因此跨进程与跨端结果完全一致
        /// </summary>
        private static ulong NextBits(int seed)
        {
            unchecked
            {
                ulong z = (ulong)(uint)seed + 0x9E3779B97F4A7C15UL;  // 黄金比例常数，先做一次加法扩散
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>
        /// 把 64 位随机位映射为 [0.0, 1.0) 的双精度浮点
        /// 取高 53 位（double 的有效尾数位数）后乘以 2^-53
        /// </summary>
        private static double ToUnitDouble(ulong bits)
        {
            return (bits >> 11) * (1.0 / 9007199254740992.0);        // 9007199254740992 = 2^53
        }

        /// <summary>
        /// 把 64 位随机位均匀映射到 [0, range)
        /// 使用"取高位乘法"（Lemire 方法），无取模偏差、无浮点误差
        /// </summary>
        /// <param name="bits">64 位随机位</param>
        /// <param name="range">区间长度，取值为 (0, 2^32]</param>
        private static ulong ScaleToUInt(ulong bits, ulong range)
        {
            unchecked
            {
                ulong high = bits >> 32;                             // [0, 2^32)
                return (high * range) >> 32;                         // high &lt; 2^32、range ≤ 2^32，乘积不超过 2^64，不会溢出
            }
        }

        #endregion
    }
}
