using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.TraitPool
{
    /// <summary>
    /// 池内条目的最小单位：一个具体等级的特性。
    ///
    /// 之所以不用裸 TraitDef 而带 TraitDegreeData，是因为「能力:1」和「能力:2」
    /// 在原版里是两个独立的 degree，commonality 与合法性都不同，
    /// 池必须能按等级粒度筛选（allowDegreeSplit）。
    /// </summary>
    public readonly struct TraitPoolEntry
    {
        /// <summary>特性定义</summary>
        public readonly TraitDef def;

        /// <summary>该特性的某个等级数据</summary>
        public readonly TraitDegreeData data;

        public TraitPoolEntry(TraitDef def, TraitDegreeData data)
        {
            this.def = def;
            this.data = data;
        }

        /// <summary>等级序号</summary>
        public int Degree => data?.degree ?? 0;

        /// <summary>包装成可给角色添加的 Trait 实例</summary>
        public Trait ToTrait() => def == null ? null : new Trait(def, Degree);

        public override string ToString() => (def?.defName ?? "null") + ":" + Degree;
    }

    /// <summary>
    /// 特性池查询器 —— 对外唯一的「从池里拿特性」入口。
    ///
    /// 【为什么调用方不该自己遍历 DefDatabase】
    /// 抽取要同时满足三件事：池归属、commonality 权重、角色适配闸门。
    /// 任何一处漏写都会造出「给角色塞了它不该有的特性」这类难查的 bug，
    /// 所以统一收口在这里，道具 / 事件 / 任务奖励都只调这几个方法。
    /// </summary>
    internal static class TraitPoolQuery
    {
        /// <summary>加权抽取时用的中间对象（class 而非 struct，方便 Remove 精确命中）</summary>
        private sealed class WeightedEntry
        {
            public TraitPoolEntry entry;
            public float weight;
        }

        /// <summary>
        /// 从池中抽取 count 个互不重复的特性。
        /// </summary>
        /// <param name="pawn">目标角色，用于适配闸门与确定性随机种子；不可为 null</param>
        /// <param name="poolKey">池 key（QING_PoolDef 的 defName，或 "QING_Pool_Tag:标签名"）</param>
        /// <param name="count">期望数量；实际可能更少（候选不足或全被闸门拦下）</param>
        /// <param name="fit">角色适配闸门档位</param>
        /// <param name="context">随机上下文标识，联机同步用；同一次抽取不要复用</param>
        /// <param name="minCommonality">额外下限，默认 0 表示「commonality 必须 &gt; 0」</param>
        public static List<Trait> DrawTraits(Pawn pawn, string poolKey, int count, TraitFitMode fit,
            string context, float minCommonality = 0f, Predicate<TraitPoolEntry> extraFilter = null)
        {
            if (pawn == null || count <= 0 || poolKey.NullOrEmpty())
            {
                return [];
            }

            // 玩家在设置里关掉的池不参与抽取（展示不受影响）
            if (!TraitPoolUtility.IsPoolEnabled(poolKey))
            {
                return [];
            }

            IReadOnlyList<TraitPoolEntry> entries = TraitPoolRegistry.GetEntries(poolKey);
            if (entries.Count == 0)
            {
                return [];
            }

            // ---- 1. 筛出可用候选 ----
            List<WeightedEntry> candidates = new List<WeightedEntry>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                TraitPoolEntry entry = entries[i];
                if (entry.def == null || entry.data == null)
                {
                    continue;
                }

                float weight = TraitPoolRegistry.GetEffectiveCommonality(entry.def, entry.data);
                if (weight <= minCommonality)
                {
                    continue;
                }

                if (!TraitPoolPawnFit.IsAllowed(pawn, entry.def, entry.data.degree, fit))
                {
                    continue;
                }

                // 调用方追加的额外筛选（例如奖励配置里「池 ∩ 旧白名单」的交集语义）。
                // 必须在候选阶段剔除，不能抽完再筛——否则 count > 1 时会出现抽不满、循环提前结束。
                if (extraFilter != null && !extraFilter(entry))
                {
                    continue;
                }

                candidates.Add(new WeightedEntry { entry = entry, weight = weight });
            }

            if (candidates.Count == 0)
            {
                return [];
            }

            // ---- 2. 按 commonality 加权、不重复抽 ----
            List<Trait> result = [];
            int toTake = count < candidates.Count ? count : candidates.Count;
            for (int i = 0; i < toTake; i++)
            {
                WeightedEntry chosen = MPSafeRandom.SelectFromListByWeight(
                    candidates, c => c.weight, pawn, context + "_" + i);
                if (chosen == null)
                {
                    break;
                }

                candidates.Remove(chosen);

                Trait trait = chosen.entry.ToTrait();
                if (trait != null)
                {
                    result.Add(trait);
                }
            }

            return result;
        }

        /// <summary>
        /// 从池中抽取 1 个特性。抽不到返回 null。
        /// </summary>
        public static Trait DrawTrait(Pawn pawn, string poolKey, TraitFitMode fit, string context,
            float minCommonality = 0f, Predicate<TraitPoolEntry> extraFilter = null)
        {
            List<Trait> list = DrawTraits(pawn, poolKey, 1, fit, context, minCommonality, extraFilter);
            return list.Count > 0 ? list[0] : null;
        }

        /// <summary>
        /// 从池中抽取 count 个特性——**不需要 Pawn** 的版本。
        ///
        /// 【为什么需要这个重载】
        /// 有些抽取发生在「物品生成时」，此刻还没有使用目标：
        /// 特性突变剂的三个候选是在物品落地时抽好的，使用时才选择目标角色。
        /// 这类场合拿不到 Pawn，也就无法走适配闸门（TraitFitMode），
        /// 只能做「池筛选 + 权重抽取」，已拥有 / 冲突等检查留给使用阶段。
        ///
        /// 【onePerTraitDef 的用途】
        /// 突变剂要求三个候选来自三个不同的 TraitDef（同一特性的不同等级不算三个），
        /// 因此抽中某个 Def 后要把它的其余 degree 一并剔除，而不是只剔除抽中的那一条。
        /// </summary>
        /// <param name="poolKey">池的 key（真实池 defName 或标签池 key）</param>
        /// <param name="count">期望数量；实际可能更少</param>
        /// <param name="context">随机上下文标识，联机同步用；同一次抽取不要复用</param>
        /// <param name="minCommonality">额外下限，默认 0 表示「commonality 必须 &gt; 0」</param>
        /// <param name="onePerTraitDef">true = 同一 TraitDef 最多出现一次</param>
        public static List<Trait> DrawTraits(string poolKey, int count, string context,
            float minCommonality = 0f, bool onePerTraitDef = false)
        {
            if (count <= 0 || poolKey.NullOrEmpty())
            {
                return [];
            }

            // 玩家在设置里关掉的池不参与抽取（与带 Pawn 的重载保持一致）
            if (!TraitPoolUtility.IsPoolEnabled(poolKey))
            {
                return [];
            }

            IReadOnlyList<TraitPoolEntry> entries = TraitPoolRegistry.GetEntries(poolKey);
            if (entries.Count == 0)
            {
                return [];
            }

            // ---- 1. 按 commonality 下限筛出候选 ----
            List<WeightedEntry> candidates = new List<WeightedEntry>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                TraitPoolEntry entry = entries[i];
                if (entry.def == null || entry.data == null)
                {
                    continue;
                }

                float weight = TraitPoolRegistry.GetEffectiveCommonality(entry.def, entry.data);
                if (weight <= minCommonality)
                {
                    continue;
                }

                candidates.Add(new WeightedEntry { entry = entry, weight = weight });
            }

            if (candidates.Count == 0)
            {
                return [];
            }

            // ---- 2. 按 commonality 加权抽 count 个，不重复 ----
            List<Trait> result = [];
            int toTake = count < candidates.Count ? count : candidates.Count;
            for (int i = 0; i < toTake; i++)
            {
                if (candidates.Count == 0)
                {
                    break;
                }

                WeightedEntry chosen = MPSafeRandom.SelectFromListByWeight(
                    candidates, c => c.weight, null, context + "_" + i);
                if (chosen == null)
                {
                    break;
                }

                if (onePerTraitDef)
                {
                    // 同一 TraitDef 的所有等级一起剔除，避免「能力:1」和「能力:2」同时出现在三个候选里
                    TraitDef chosenDef = chosen.entry.def;
                    candidates.RemoveAll(c => c.entry.def == chosenDef);
                }
                else
                {
                    candidates.Remove(chosen);
                }

                Trait trait = chosen.entry.ToTrait();
                if (trait != null)
                {
                    result.Add(trait);
                }
            }

            return result;
        }

        /// <summary>
        /// 取池内全部特性（不涉及角色，不做适配闸门）。
        /// 用于 UI 展示、批量统计、以及需要自己再做二次筛选的场合。
        /// </summary>
        public static List<Trait> GetAllTraits(string poolKey)
        {
            IReadOnlyList<TraitPoolEntry> entries = TraitPoolRegistry.GetEntries(poolKey);
            List<Trait> result = new List<Trait>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                Trait trait = entries[i].ToTrait();
                if (trait != null)
                {
                    result.Add(trait);
                }
            }

            return result;
        }

        /// <summary>判断某个具体等级的特性是否属于指定池</summary>
        public static bool Contains(string poolKey, TraitDef def, int degree)
        {
            if (def?.degreeDatas == null)
            {
                return false;
            }

            TraitDegreeData data = def.degreeDatas.FirstOrDefault(d => d != null && d.degree == degree);
            return data != null && TraitPoolRegistry.PoolContains(poolKey, def, data);
        }

        /// <summary>
        /// 判断某个已存在的 Trait 实例是否属于指定池（按它的 degree 判定）。
        /// </summary>
        public static bool Contains(string poolKey, Trait trait)
        {
            return trait?.def != null && Contains(poolKey, trait.def, trait.Degree);
        }
    }
}
