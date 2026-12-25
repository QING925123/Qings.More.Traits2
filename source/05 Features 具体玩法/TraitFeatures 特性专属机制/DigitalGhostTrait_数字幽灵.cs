using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 数字幽灵特性 - 仿生体效率加成系统 (V3.1 精简稳健版)
    ///
    /// 设计意图：每有1件仿生体，所有仿生体效率+2%，最高40%
    ///
    /// V3.1 优化说明：
    /// - 移除所有全局计数器/轮询机制，直接用逐人 HasTrait 检查（够快）
    /// - 合并仿生体部件判断 + 全局仿生体计数 两次 hediff 遍历为一次
    /// - 简化 IsValidPawn，移除 pawn.Map 访问（触发内部查找）
    /// - 清理补丁直接调用 CleanupCache（内部已判空），无条件开销仅一次自增
    /// - 修复 Character Editor 等外部工具添加特性不生效的问题
    /// </summary>
    public static class DigitalGhostTrait
    {
        // 特性DefName
        public const string TraitDefName = "QING_SZYL";

        // 每件仿生体提供的效率加成（2% = 0.02）
        public const float EfficiencyPerBionic = 0.02f;

        // 最大效率加成上限（40% = 0.40）
        public const float MaxEfficiencyBonus = 0.40f;

        // 数字共鸣蓝色（与XML描述一致）
        public const string ResonanceColor = "#1E90FF";

        // 缓存字典：Pawn -> (仿生体数量, 效率加成, 最后更新时间)
        private static readonly Dictionary<int, BionicCacheEntry> Cache = [];

        // 缓存有效时间（秒）
        private const float CacheDuration = 2f;

        // 缓存TraitDef，避免每次查询DefDatabase
        private static TraitDef cachedTraitDef;

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让仿生体效率缓存接入 CacheRegistry 的统一生命周期（读档 / 开新档时清空）
        ///
        /// 为什么必须清：Cache 的键是 pawn.thingIDNumber，而 thingIDNumber 只在单个存档内唯一 ——
        /// 读档后新存档的 Pawn 可能复用同一个号，于是会读到上一个存档的仿生体数量与效率加成。
        /// cachedTraitDef 也一并清掉：Def 数据库可能已被重载，旧引用不再可信。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "DigitalGhostBionicCache";

            public override int ItemCount => Cache.Count;

            /// <summary>
            /// 作用域：GameState —— 缓存的是本存档 Pawn 的仿生体统计
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：134 —— 纯查询缓存，无依赖
            /// </summary>
            public override int ClearPriority => 134;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空仿生体效率缓存与 TraitDef 缓存
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// 清空无副作用：下一次查询会用 Pawn 当前状态重新计算并写回。
        /// </summary>
        public static void ClearAll()
        {
            Cache.Clear();
            cachedTraitDef = null;
        }

        /// <summary>
        /// 缓存条目结构
        /// </summary>
        private readonly struct BionicCacheEntry(int count, float bonus, float time)
        {
            public readonly int BionicCount = count;
            public readonly float EfficiencyBonus = bonus;
            public readonly float CacheTime = time;
        }

        /// <summary>
        /// 获取缓存的TraitDef
        /// </summary>
        public static TraitDef GetCachedTraitDef()
        {
            cachedTraitDef ??= DefDatabase<TraitDef>.GetNamedSilentFail(TraitDefName);
            return cachedTraitDef;
        }

        /// <summary>
        /// 检查角色是否拥有数字幽灵特性
        /// </summary>
        public static bool HasDigitalGhostTrait(Pawn pawn)
        {
            if (pawn?.story?.traits == null)
                return false;

            // 使用缓存的TraitDef
            TraitDef traitDef = GetCachedTraitDef();
            if (traitDef == null)
                return false;

            return pawn.story.traits.HasTrait(traitDef);
        }

        /// <summary>
        /// 检查Pawn是否有效
        /// </summary>
        public static bool IsValidPawn(Pawn pawn)
        {
            return pawn != null && !pawn.Destroyed && !pawn.Dead;
        }

        /// <summary>
        /// 获取角色身上的仿生体植入物数量（带缓存）
        /// </summary>
        public static int GetBionicCount(Pawn pawn)
        {
            if (pawn?.health?.hediffSet?.hediffs == null)
                return 0;

            int pawnId = pawn.thingIDNumber;
            float currentTime = Time.time;

            // 检查缓存是否有效
            if (Cache.TryGetValue(pawnId, out BionicCacheEntry entry))
            {
                if (currentTime - entry.CacheTime < CacheDuration)
                {
                    CacheManagerImpl.Instance.RecordHit();
                    return entry.BionicCount;
                }
            }

            CacheManagerImpl.Instance.RecordMiss();

            // 重新计算仿生体数量
            int count = 0;
            HashSet<BodyPartRecord> processedParts = [];

            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediff.def != null && hediff.def.countsAsAddedPartOrImplant && hediff.Part != null)
                {
                    if (!processedParts.Contains(hediff.Part))
                    {
                        count++;
                        processedParts.Add(hediff.Part);
                    }
                }
            }

            float bonus = CalculateEfficiencyBonus(count);

            // 更新缓存
            Cache[pawnId] = new BionicCacheEntry(count, bonus, currentTime);

            return count;
        }

        /// <summary>
        /// 获取效率加成（带缓存）
        /// </summary>
        public static float GetEfficiencyBonus(Pawn pawn)
        {
            if (pawn == null)
                return 0f;

            int count = GetBionicCount(pawn);
            return CalculateEfficiencyBonus(count);
        }

        /// <summary>
        /// 计算效率加成
        /// 公式：min(仿生体数量 * 2%, 40%)
        /// </summary>
        public static float CalculateEfficiencyBonus(int bionicCount)
        {
            float bonus = bionicCount * EfficiencyPerBionic;
            bonus = Mathf.Min(bonus, MaxEfficiencyBonus);
            return bonus;
        }

        /// <summary>
        /// 获取效率加成百分比（用于显示）
        /// </summary>
        public static int GetEfficiencyBonusPercent(int bionicCount)
        {
            float bonus = bionicCount * EfficiencyPerBionic;
            bonus = Mathf.Min(bonus, MaxEfficiencyBonus);
            return Mathf.RoundToInt(bonus * 100f);
        }

        /// <summary>
        /// 清理已销毁Pawn的缓存
        /// </summary>
        public static void CleanupCache()
        {
            if (Cache.Count == 0)
                return;

            List<int> toRemove = [];
            float currentTime = Time.time;

            foreach (var kvp in Cache)
            {
                if (currentTime - kvp.Value.CacheTime > 10f)
                {
                    toRemove.Add(kvp.Key);
                }
            }

            foreach (int id in toRemove)
            {
                Cache.Remove(id);
            }
        }
    }

    /// <summary>
    /// Harmony补丁：修改仿生体部件效率计算
    /// 目标：PawnCapacityUtility.CalculatePartEfficiency
    ///
    /// V3.1 优化：
    /// - 无全局计数器/轮询，直接逐人 HasTrait 检查（足够高效）
    /// - 合并仿生体部件判断 + 全局仿生体计数 两次遍历为一次
    /// - 简化基础校验（移除 pawn.Map 访问）
    /// - 内联 hediff 循环，使用 for 替代 foreach
    /// </summary>
    [HarmonyPatch(typeof(PawnCapacityUtility), "CalculatePartEfficiency")]
    [QingPatchOwner("Trait")]
    internal static class DigitalGhost_Efficiency_Patch
    {
        // 防止重复应用加成的标记
        private static readonly HashSet<string> AppliedBonus = [];

        // 上次清理时间
        private static int lastCleanupTick = 0;

        // 清理间隔（10秒）
        private const int CleanupInterval = 600;

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让「已应用加成」标记集合接入 CacheRegistry 的统一生命周期
        ///
        /// 为什么必须清：
        ///   1. AppliedBonus 的键是部件标识字符串，跨存档残留会让新存档的同名部件
        ///      被误判为「本 Tick 已应用过加成」，从而整体漏掉加成；
        ///   2. lastCleanupTick 保存的是上一个存档的 TicksGame，
        ///      读入一个 tick 更小的存档后 `TicksGame - lastCleanupTick` 长期为负，
        ///      清理条件永不成立，集合再也得不到回收。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "DigitalGhostBonusMark";

            public override int ItemCount => AppliedBonus.Count;

            /// <summary>
            /// 作用域：GameState —— 标记的是「本 Tick 内已加成的部件」
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：135 —— 与仿生体缓存同批清理
            /// </summary>
            public override int ClearPriority => 135;

            /// <summary>
            /// 状态存储型缓存：AppliedBonus 只是「本次已加过加成」的记号集合，没有命中率概念
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空加成标记集合并复位清理计时
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// </summary>
        public static void ClearAll()
        {
            AppliedBonus.Clear();
            lastCleanupTick = 0;
        }

        /// <summary>
        /// 清理AppliedBonus集合
        /// </summary>
        private static void CleanupAppliedBonus()
        {
            if (Find.TickManager.TicksGame - lastCleanupTick >= CleanupInterval)
            {
                lastCleanupTick = Find.TickManager.TicksGame;
                AppliedBonus.Clear();
            }
        }

        /// <summary>
        /// 后置补丁：在原始效率计算完成后，应用数字共鸣加成
        /// </summary>
        public static void Postfix(HediffSet diffSet, BodyPartRecord part, ref float __result)
        {
            // 快速排除：效率为0或负数
            if (__result <= 0f)
                return;

            // 定期清理AppliedBonus集合
            CleanupAppliedBonus();

            // 基础校验
            Pawn pawn = diffSet?.pawn;
            if (pawn == null || pawn.Destroyed || pawn.Dead || part == null)
                return;

            // 检查是否拥有数字幽灵特性（快速：TraitDef已缓存）
            if (!DigitalGhostTrait.HasDigitalGhostTrait(pawn))
                return;

            // 一次遍历：同时完成"本部件是否为仿生体"和"全局仿生体计数"
            List<Hediff> hediffs = diffSet.hediffs;
            bool isBionic = false;
            int bionicCount = 0;
            HashSet<BodyPartRecord> processedParts = null;

            for (int i = 0, len = hediffs.Count; i < len; i++)
            {
                Hediff hediff = hediffs[i];
                if (hediff?.def == null || hediff.Part == null)
                    continue;
                if (!hediff.def.countsAsAddedPartOrImplant)
                    continue;

                if (hediff.Part == part)
                    isBionic = true;

                processedParts ??= [];
                if (processedParts.Add(hediff.Part))
                    bionicCount++;
            }

            // 如果不是仿生体，不应用加成
            if (!isBionic)
                return;

            // 生成唯一标识符，防止重复应用加成
            string key = $"{pawn.thingIDNumber}_{part.def.defName}";
            if (AppliedBonus.Contains(key))
                return;

            // 应用效率加成（使用加算，不是乘算）
            float bonus = DigitalGhostTrait.CalculateEfficiencyBonus(bionicCount);
            // 确保加成不超过最大上限
            __result += bonus;

            // 添加到已应用集合
            AppliedBonus.Add(key);

            // 延迟清理，避免内存泄漏
            Verse.LongEventHandler.ExecuteWhenFinished(() =>
            {
                AppliedBonus.Remove(key);
            });
        }
    }

    /// <summary>
    /// Harmony补丁：在健康面板提示中添加数字共鸣信息
    /// 目标：HealthCardUtility.GetTooltip
    /// </summary>
    [HarmonyPatch(typeof(HealthCardUtility), "GetTooltip")]
    [QingPatchOwner("Trait")]
    internal static class DigitalGhost_Tooltip_Patch
    {
        /// <summary>
        /// 后置补丁：在提示文本中添加数字共鸣信息
        /// </summary>
        public static void Postfix(Pawn pawn, BodyPartRecord part, ref string __result)
        {
            // 基础校验
            if (pawn?.story?.traits == null || part == null)
                return;

            if (pawn.Destroyed || pawn.Dead)
                return;

            // 检查是否拥有数字幽灵特性
            if (!DigitalGhostTrait.HasDigitalGhostTrait(pawn))
                return;

            // 快速检查该部件是否为仿生体植入物
            bool isBionic = false;
            if (pawn.health?.hediffSet?.hediffs != null)
            {
                List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
                for (int i = 0, len = hediffs.Count; i < len; i++)
                {
                    Hediff hediff = hediffs[i];
                    if (hediff?.Part == part && hediff.def != null && hediff.def.countsAsAddedPartOrImplant)
                    {
                        isBionic = true;
                        break;
                    }
                }
            }

            // 如果不是仿生体，不添加提示
            if (!isBionic)
                return;

            // 获取仿生体数量和效率加成
            int bionicCount = DigitalGhostTrait.GetBionicCount(pawn);
            int bonusPercent = DigitalGhostTrait.GetEfficiencyBonusPercent(bionicCount);

            // 构建提示文本，格式：数字共鸣：效率+X%（来自Y件仿生体植入），X/40
            string tooltipText;
            try
            {
                tooltipText = "QING_DigitalGhost_EfficiencyTooltipWithLimit".Translate(bonusPercent, bionicCount, 40);
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                // 使用翻译键作为后备，确保文本一致
                tooltipText = "QING_DigitalGhost_FallbackTooltip".Translate(bonusPercent, bionicCount, 40);
            }

            // 检查是否已经添加过相同的提示（避免重复）
            if (__result.Contains("数字共鸣：") || __result.Contains("Digital Resonance:"))
                return;

            // 构建提示文本（使用单一蓝色）
            StringBuilder sb = new(__result);
            sb.AppendLine();
            sb.AppendLine();
            sb.Append($"<color={DigitalGhostTrait.ResonanceColor}>{tooltipText}</color>");
            __result = sb.ToString();
        }
    }

    /// <summary>
    /// 定期清理缓存的补丁
    /// CleanupCache 内部已判断 Cache.Count == 0，无缓存时近乎零开销
    /// </summary>
    [HarmonyPatch(typeof(TickManager), "DoSingleTick")]
    [QingPatchOwner("Trait")]
    internal static class DigitalGhost_Cleanup_Patch
    {
        private static int tickCounter = 0;

        public static void Postfix()
        {
            tickCounter++;
            if (tickCounter >= 600)
            {
                DigitalGhostTrait.CleanupCache();
                tickCounter = 0;
            }
        }
    }
}
