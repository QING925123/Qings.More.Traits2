using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 数字幽灵特性 - 仿生体效率加成系统
    /// 设计意图：每有1件仿生体，所有仿生体效率+2%，最高40%
    /// 显示值为实际值的2倍，因为实际计算会被执行两次
    /// 优化版本：修复重复计算、简化闪烁、大幅提升性能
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

        // 全局特性存在标记，用于快速检查殖民地是否有任何角色拥有此特性
        private static bool? _hasAnyDigitalGhostTrait;
        private static int _lastCheckTick = -1;
        private const int CheckInterval = 600; // 每10秒检查一次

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
            if (cachedTraitDef == null)
            {
                cachedTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail(TraitDefName);
            }
            return cachedTraitDef;
        }

        /// <summary>
        /// 检查殖民地是否有任何角色拥有数字幽灵特性
        /// </summary>
        public static bool HasAnyDigitalGhostTrait()
        {
            // 检查是否需要更新状态
            if (!_hasAnyDigitalGhostTrait.HasValue || Find.TickManager.TicksGame - _lastCheckTick >= CheckInterval)
            {
                _lastCheckTick = Find.TickManager.TicksGame;
                TraitDef traitDef = GetCachedTraitDef();
                if (traitDef == null)
                {
                    _hasAnyDigitalGhostTrait = false;
                    return false;
                }

                // 检查所有殖民地Pawn
                bool found = false;
                foreach (Pawn pawn in PawnsFinder.AllMaps_FreeColonistsAndPrisoners)
                {
                    if (pawn?.story?.traits != null && pawn.story.traits.HasTrait(traitDef))
                    {
                        found = true;
                        break;
                    }
                }
                _hasAnyDigitalGhostTrait = found;
            }
            return _hasAnyDigitalGhostTrait.Value;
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
        /// 检查Pawn是否有效（避免计算已销毁的角色）
        /// </summary>
        public static bool IsValidPawn(Pawn pawn)
        {
            return pawn != null && !pawn.Destroyed && pawn.Map != null;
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
                // 缓存未过期且Pawn健康状态未改变，直接返回缓存值
                if (currentTime - entry.CacheTime < CacheDuration)
                {
                    return entry.BionicCount;
                }
            }

            // 重新计算仿生体数量
            int count = 0;
            HashSet<BodyPartRecord> processedParts = [];

            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                // 检查hediff是否为仿生体植入物且有身体部位
                if (hediff.def != null && hediff.def.countsAsAddedPartOrImplant && hediff.Part != null)
                {
                    // 确保每个身体部位只统计一次
                    if (!processedParts.Contains(hediff.Part))
                    {
                        count++;
                        processedParts.Add(hediff.Part);
                    }
                }
            }

            // 计算效率加成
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

            // 直接调用GetBionicCount获取最新的仿生体数量和效率加成
            // 这样可以确保缓存被更新，并且返回的是最新的效率加成
            int count = GetBionicCount(pawn);
            return CalculateEfficiencyBonus(count);
        }

        /// <summary>
        /// 计算效率加成
        /// 公式：min(仿生体数量 * 1%, 30%)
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
            List<int> toRemove = [];
            float currentTime = Time.time;

            foreach (var kvp in Cache)
            {
                // 移除过期超过10秒的缓存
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
    /// </summary>
    [HarmonyPatch(typeof(PawnCapacityUtility), "CalculatePartEfficiency")]
    public static class DigitalGhost_Efficiency_Patch
    {
        // 防止重复应用加成的标记
        private static readonly HashSet<string> AppliedBonus = [];
        // 上次清理时间
        private static int lastCleanupTick = 0;
        // 清理间隔（10秒）
        private const int CleanupInterval = 600;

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

            // 全局特性存在检查：如果殖民地中没有任何角色拥有数字幽灵特性，直接返回
            if (!DigitalGhostTrait.HasAnyDigitalGhostTrait())
                return;

            // 定期清理AppliedBonus集合
            CleanupAppliedBonus();

            // 基础校验
            if (diffSet?.pawn == null || part == null)
                return;

            Pawn pawn = diffSet.pawn;

            // 性能优化：只处理有效角色
            if (!DigitalGhostTrait.IsValidPawn(pawn))
                return;

            // 检查是否拥有数字幽灵特性
            if (!DigitalGhostTrait.HasDigitalGhostTrait(pawn))
                return;

            // 快速检查该部件是否为仿生体植入物
            bool isBionic = false;
            List<Hediff> hediffs = diffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                if (hediff != null && hediff.Part == part && hediff.def != null && hediff.def.countsAsAddedPartOrImplant)
                {
                    isBionic = true;
                    break;
                }
            }

            // 如果不是仿生体，不应用加成
            if (!isBionic)
                return;

            // 生成唯一标识符，防止重复应用加成
            string key = $"{pawn.thingIDNumber}_{part.def.defName}";
            if (AppliedBonus.Contains(key))
                return;

            // 应用效率加成（使用加算，不是乘算）
            float bonus = DigitalGhostTrait.GetEfficiencyBonus(pawn);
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
    public static class DigitalGhost_Tooltip_Patch
    {
        /// <summary>
        /// 后置补丁：在提示文本中添加数字共鸣信息
        /// </summary>
        public static void Postfix(Pawn pawn, BodyPartRecord part, ref string __result)
        {
            // 全局特性存在检查：如果殖民地中没有任何角色拥有数字幽灵特性，直接返回
            if (!DigitalGhostTrait.HasAnyDigitalGhostTrait())
                return;

            // 基础校验
            if (pawn?.story?.traits == null || part == null)
                return;

            // 性能优化：只处理有效角色
            if (!DigitalGhostTrait.IsValidPawn(pawn))
                return;

            // 检查是否拥有数字幽灵特性
            if (!DigitalGhostTrait.HasDigitalGhostTrait(pawn))
                return;

            // 快速检查该部件是否为仿生体植入物
            bool isBionic = false;
            if (pawn.health?.hediffSet?.hediffs != null)
            {
                List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
                for (int i = 0; i < hediffs.Count; i++)
                {
                    Hediff hediff = hediffs[i];
                    if (hediff != null && hediff.Part == part && hediff.def != null && hediff.def.countsAsAddedPartOrImplant)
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
            catch
            {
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
    /// </summary>
    [HarmonyPatch(typeof(TickManager), "DoSingleTick")]
    public static class DigitalGhost_Cleanup_Patch
    {
        private static int tickCounter = 0;

        public static void Postfix()
        {
            // 每600tick（约10秒游戏时间）清理一次缓存
            tickCounter++;
            if (tickCounter >= 600)
            {
                DigitalGhostTrait.CleanupCache();
                tickCounter = 0;
            }
        }
    }
}
