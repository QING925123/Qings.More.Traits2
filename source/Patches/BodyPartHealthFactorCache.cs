using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 部位血量乘数缓存管理器
    /// 仿照 Elite Raid Plus 的 BodyPartHealthFactorCache 架构
    /// 数据来源：手动计算（遍历traits的statOffsets + hediffs的statOffsets/statFactors）
    /// 避免使用 GetStatValue 以防止 stat 缓存未更新的问题
    /// </summary>
    public static class BodyPartHealthFactorCache
    {
        private const float MinFactor = 0.05f;
        private const float MaxFactor = 100f;

        private static readonly Dictionary<Pawn, float> cachedFactors = [];
        private const string StatDefName = "QING_BodyPartMaxHealthFactor";

        public static bool TryGetFactor(Pawn pawn, out float factor)
        {
            factor = 1f;
            if (pawn == null || pawn.Destroyed) return false;
            if (cachedFactors.TryGetValue(pawn, out factor))
            {
                factor = ClampFactor(factor);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 手动计算Pawn的部位血量乘数
        /// 从 baseValue(1) 开始，累加所有trait的statOffsets，再应用hediffs的影响
        /// </summary>
        public static void SetFactor(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed) return;

            float factor = 1f;

            // 1. 累加特性的 statOffsets
            if (pawn.story?.traits != null)
            {
                var allTraits = pawn.story?.traits?.allTraits;
                if (allTraits != null)
                {
                    for (int i = 0; i < allTraits.Count; i++)
                    {
                        Trait trait = allTraits[i];
                        if (trait?.def == null) continue;

                        TraitDegreeData curData = trait.CurrentData;
                        if (curData == null) continue;

                        if (curData.statOffsets != null && curData.statOffsets.Count > 0)
                        {
                            for (int j = 0; j < curData.statOffsets.Count; j++)
                            {
                                var offset = curData.statOffsets[j];
                                if (offset.stat != null && offset.stat.defName == StatDefName)
                                {
                                    factor += offset.value;
                                }
                            }
                        }
                    }
                }
            }

            // 2. 应用健康状态的 statOffsets（加法）和 statFactors（乘法）
            if (pawn.health?.hediffSet?.hediffs != null)
            {
                var hediffs = pawn.health.hediffSet.hediffs;
                for (int i = 0; i < hediffs.Count; i++)
                {
                    Hediff hediff = hediffs[i];
                    if (hediff == null || hediff.def == null) continue;

                    HediffStage stage = hediff.CurStage;
                    if (stage == null) continue;

                    if (stage.statOffsets != null)
                    {
                        for (int j = 0; j < stage.statOffsets.Count; j++)
                        {
                            var offset = stage.statOffsets[j];
                            if (offset.stat != null && offset.stat.defName == StatDefName)
                            {
                                factor += offset.value;
                            }
                        }
                    }

                    if (stage.statFactors != null)
                    {
                        for (int j = 0; j < stage.statFactors.Count; j++)
                        {
                            var fac = stage.statFactors[j];
                            if (fac.stat != null && fac.stat.defName == StatDefName)
                            {
                                factor *= fac.value;
                            }
                        }
                    }
                }
            }

            factor = ClampFactor(factor);

            Log.Message("[QING] SetFactor | Pawn=" + (pawn.LabelShortCap ?? "null") + 
                " | 结果=" + factor.ToString("0.###"));

            if (Mathf.Approximately(factor, 1f))
            {
                bool had = cachedFactors.ContainsKey(pawn);
                cachedFactors.Remove(pawn);
                if (had) Log.Message("[QING] -> 因factor=1, 已清除缓存");
            }
            else
            {
                cachedFactors[pawn] = factor;
                Log.Message("[QING] -> 已写入缓存");
            }
        }

        public static void Clear(Pawn pawn)
        {
            if (pawn != null && cachedFactors.ContainsKey(pawn))
            {
                cachedFactors.Remove(pawn);
            }
        }

        public static void RefreshFromPawn(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed) { Clear(pawn); return; }
            SetFactor(pawn);
        }

        public static void CleanupInvalidPawns()
        {
            var invalidPawns = cachedFactors.Keys.Where(p => p == null || p.Destroyed).ToList();
            for (int i = 0; i < invalidPawns.Count; i++) cachedFactors.Remove(invalidPawns[i]);
        }

        private static float ClampFactor(float factor)
        {
            if (factor <= 0f || float.IsNaN(factor) || float.IsInfinity(factor)) return 1f;
            if (factor < MinFactor) return MinFactor;
            if (factor > MaxFactor) return MaxFactor;
            return factor;
        }
    }
}
