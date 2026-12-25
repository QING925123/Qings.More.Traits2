using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 部位血量乘数补丁（V2.0 优化版）
    ///
    /// 核心功能：
    /// 1. 拦截 BodyPartDef.GetMaxHealth，应用部位血量乘数
    /// 2. 同步修改 Pawn_HealthTracker.LethalDamageThreshold（致死伤害阈值）
    ///
    /// 缓存刷新策略：
    /// - 特性变化：使用 Invalidate() 标记失效（懒加载重算），且仅相关特性才触发
    /// - 健康状态变化：使用 Invalidate() 标记失效，且仅相关 hediff 才触发
    /// - 首次访问时自动计算，避免不必要的预计算开销
    ///
    /// 方案 A 门控（降低 BodyPartDef.GetMaxHealth 这个超高频方法的开销）：
    /// - 门控一：BodyPartHealthFactorCache.AnyDefUsesStat —— 全游戏无任何 Def 使用该 stat 时零开销
    /// - 门控二：BodyPartHealthFactorCache.PawnHasAnyRelevantDef —— 角色不带相关特性 / hediff 时短路，
    ///           不再进入 ConditionalWeakTable 查询（动物 / 袭击者 / 机械体等绝大多数单位在此返回）
    /// - 热路径不再做命中率统计打点（TracksStatistics = false）
    ///
    /// 补丁覆盖范围：
    /// - TraitSet.GainTrait / RemoveTrait：特性变化监听
    /// - Pawn_HealthTracker.AddHediff：健康状态添加
    /// - Pawn_HealthTracker.RemoveHediff：健康状态移除
    ///
    /// CE兼容补丁已迁移至 Patch_角色编辑器.cs 统一管理
    /// 
    /// 优化说明：
    /// - 使用 FieldRef 替代 FieldInfo / Traverse，消除装箱开销，提升性能
    /// </summary>
    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class Patch_BodyPartHealthFactor
    {
        // 使用 FieldRef 替代 FieldInfo / Traverse，性能更好，类型安全
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> healthTrackerPawnRef =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");
        private static readonly AccessTools.FieldRef<TraitSet, Pawn> traitSetPawnRef =
            AccessTools.FieldRefAccess<TraitSet, Pawn>("pawn");

        #region 核心补丁

        [HarmonyPatch(typeof(BodyPartDef), "GetMaxHealth")]
        [HarmonyPostfix]
        public static void BodyPartDef_GetMaxHealth_Postfix(Pawn pawn, ref float __result)
        {
            if (__result <= 0f) return;

            if (pawn == null) return;

            // 方案 A 门控一：全游戏没有任何 Def 使用该 stat → 直接返回（最廉价，仅一次 bool 读取）
            if (!BodyPartHealthFactorCache.AnyDefUsesStat) return;

            // 方案 A 门控二：该角色身上没有任何相关特性 / 健康状态 → 直接返回
            // 动物、袭击者、机械体等绝大多数单位都会在这里短路，
            // 不再进入 ConditionalWeakTable 查询与精算逻辑
            if (!BodyPartHealthFactorCache.PawnHasAnyRelevantDef(pawn)) return;

            if (BodyPartHealthFactorCache.TryGetFactor(pawn, out float factor))
            {
                if (factor != 1f)
                {
                    __result *= factor;
                    __result = (float)Math.Floor((double)__result);
                    if (__result < 1f) __result = 1f;
                }
            }
        }

        [HarmonyPatch(typeof(Pawn_HealthTracker), "get_LethalDamageThreshold")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_LethalDamageThreshold_Postfix(Pawn_HealthTracker __instance, ref float __result)
        {
            if (__result <= 0f || __instance == null) return;

            Pawn pawn = healthTrackerPawnRef(__instance);

            if (pawn == null) return;

            // 方案 A 门控：与 GetMaxHealth 保持一致的二级短路，避免无关角色进入缓存查询
            if (!BodyPartHealthFactorCache.AnyDefUsesStat) return;
            if (!BodyPartHealthFactorCache.PawnHasAnyRelevantDef(pawn)) return;

            if (BodyPartHealthFactorCache.TryGetFactor(pawn, out float factor))
            {
                if (factor != 1f) __result *= factor;
            }
        }

        #endregion

        #region 特性变化监听

        /// <summary>
        /// 补丁：特性添加时标记缓存失效
        /// 方案 A：仅当添加的是「相关特性」（degreeData 声明了该 stat）才失效，
        /// 无关特性的增删不改变因子值，跳过可省掉大量无谓的缓存失效操作
        /// </summary>
        [HarmonyPatch(typeof(TraitSet), "GainTrait")]
        [HarmonyPostfix]
        public static void TraitSet_GainTrait_Postfix(TraitSet __instance, Trait trait)
        {
            if (!BodyPartHealthFactorCache.IsRelevantTrait(trait?.def)) return;

            Pawn pawn = traitSetPawnRef(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        /// <summary>
        /// 补丁：特性移除时标记缓存失效
        /// 方案 A：同 GainTrait，仅相关特性才触发失效
        /// </summary>
        [HarmonyPatch(typeof(TraitSet), "RemoveTrait")]
        [HarmonyPostfix]
        public static void TraitSet_RemoveTrait_Postfix(TraitSet __instance, Trait trait)
        {
            if (!BodyPartHealthFactorCache.IsRelevantTrait(trait?.def)) return;

            Pawn pawn = traitSetPawnRef(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        #endregion

        #region 健康状态变化监听

        /// <summary>
        /// 补丁：健康状态添加时标记缓存失效（V2.0新增）
        /// 方案 A：AddHediff 在中弹 / 受伤时是高频调用，仅相关 hediff 才需要失效缓存
        ///
        /// 【AddHediff 上的三个补丁之一，勿再新增】
        /// 本方法是 AddHediff 上仅存的 3 个挂钩点之一（另两个在 PatchManager_Event_事件管理.cs：
        /// 事件总线 Prefix「拦截」、事件计数 Postfix「统计」）。
        /// 2026-11 起所有「要拦截某种 hediff」的需求统一走 Qing_EventSystem.OnHediffAdding，
        /// 不要再往 AddHediff 上加 Prefix。
        /// 优先级定为 First：缓存失效必须早于事件计数，避免订阅者读到过期的部位血量系数。
        /// </summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff",
        [
            typeof(Hediff),
            typeof(BodyPartRecord),
            typeof(DamageInfo?),
            typeof(DamageWorker.DamageResult)
        ])]
        [HarmonyPriority(Priority.First)]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_AddHediff_Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            PerfMonitor.MarkMountReturn(hediff);
            using var sample = PerfMonitor.MeasureMountHook(PerfModule.BodyAdd);
            if (!BodyPartHealthFactorCache.IsRelevantHediff(hediff?.def)) return;

            Pawn pawn = healthTrackerPawnRef(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        /// <summary>
        /// 补丁：健康状态移除时标记缓存失效
        /// 方案 A：同 AddHediff，仅相关 hediff 才触发失效
        /// </summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "RemoveHediff")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_RemoveHediff_Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            using var sample = PerfMonitor.MeasureRemoveHook();
            if (!BodyPartHealthFactorCache.IsRelevantHediff(hediff?.def)) return;

            Pawn pawn = healthTrackerPawnRef(__instance);

            if (pawn != null)
            {
                BodyPartHealthFactorCache.Invalidate(pawn);
            }
        }

        #endregion
    }

    // 仅包围本模组自身的一次 AddHediff。原版移动、操作计算共用这个入口。
    // 不缓存部位健康、义肢或能力值，保持实时计算顺序。
    [HarmonyPatch(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateLimbEfficiency))]
    [QingPatchOwner("Trait")]
    internal static class MountLimbEfficiency
    {
        [ThreadStatic] private static HediffSet activeSet;
        [ThreadStatic] private static Func<Pawn, BodyDef> activeBody;

        internal readonly ref struct MountScope
        {
            private readonly HediffSet previous;
            private readonly Func<Pawn, BodyDef> previousBody;

            internal MountScope(HediffSet current, Func<Pawn, BodyDef> body = null)
            {
                previous = activeSet;
                previousBody = activeBody;
                activeSet = current;
                activeBody = body;
            }

            public void Dispose()
            {
                activeSet = previous;
                activeBody = previousBody;
            }
        }

        // 装配完成后先解析一次补丁表；真实挂载仍读四个签名，晚装或卸载补丁会失效。
        internal static void Warmup()
        {
            try { _ = Compatibility.Resolve(); }
            catch (Exception ex) { LogUtil.Warning("[QING] 肢体兼容预检失败，挂载时重新核验 " + ex.GetType().Name); }
        }

        internal static MountScope Enter(HediffSet current)
        {
            if (Current.Game == null || current == null) return new MountScope(null);
            try
            {
                var route = Compatibility.Resolve();
                if (route.BlockedBy == null) return new MountScope(current, route.Body);
                PerfMonitor.RecordLimbConflict(route.BlockedBy);
            }
            catch (Exception ex)
            {
                // 不能确认安全性时仍执行原版。只在采样中保留第一条原因，避免逐次写日志。
                PerfMonitor.RecordLimbConflict(ex.GetType().FullName);
            }
            return new MountScope(null);
        }

        // Harmony 的公开 GetPatchInfo 会反序列化补丁，不能每次挂载都调。
        // 只用共享表的四个条目引用判断失效。Harmony 在同一把锁下替换 byte[]，
        // 不解析或修改其内容。若内部布局变化，改为每次用公开 API 核验。
        private sealed class Compatibility
        {
            private static readonly MethodInfo target = AccessTools.Method(typeof(PawnCapacityUtility), nameof(PawnCapacityUtility.CalculateLimbEfficiency));
            private static readonly MethodInfo connected = AccessTools.Method(typeof(BodyPartRecord), nameof(BodyPartRecord.GetConnectedParts));
            private static readonly MethodInfo hasChild = AccessTools.Method(typeof(BodyPartRecord), nameof(BodyPartRecord.HasChildParts));
            private static readonly MethodInfo children = AccessTools.Method(typeof(BodyPartRecord), nameof(BodyPartRecord.GetChildParts));
            private static readonly Dictionary<MethodBase, byte[]> state = TryGetState();
            private static volatile Compatibility cached;

            private readonly record struct Stamp(byte[] Target, byte[] Connected, byte[] HasChild, byte[] Children);
            private readonly Stamp stamp;
            internal readonly string BlockedBy;
            internal readonly Func<Pawn, BodyDef> Body;

            private static Dictionary<MethodBase, byte[]> TryGetState()
            {
                try
                {
                    var type = typeof(HarmonyLib.Harmony).Assembly.GetType("HarmonyLib.HarmonySharedState");
                    return type?.GetField("state", BindingFlags.NonPublic | BindingFlags.Static)
                        ?.GetValue(null) as Dictionary<MethodBase, byte[]>;
                }
                catch (Exception) { return null; }
            }

            private static Stamp ReadStamp()
            {
                lock (state)
                {
                    state.TryGetValue(target, out var a);
                    state.TryGetValue(connected, out var b);
                    state.TryGetValue(hasChild, out var c);
                    state.TryGetValue(children, out var d);
                    return new Stamp(a, b, c, d);
                }
            }

            internal static Compatibility Resolve()
            {
                if (state == null) return new Compatibility(default(Stamp));
                var snapshot = ReadStamp();
                var prior = cached;
                if (prior != null && prior.stamp == snapshot) return prior;

                // 锁外查询，避免与 Harmony 自身的补丁锁形成反向锁序。
                var result = new Compatibility(snapshot);
                if (snapshot != ReadStamp()) return new Compatibility("Harmony");
                cached = result;
                return result;
            }

            private Compatibility(string reason) => BlockedBy = reason;

            private Compatibility(Stamp snapshot)
            {
                stamp = snapshot;
                var info = HarmonyLib.Harmony.GetPatchInfo(target);
                if (info == null || info.Prefixes.Count == 0)
                {
                    BlockedBy = target.Name + " / MountLimbEfficiency.Prefix";
                    return;
                }
                bool found = false;
                foreach (var prefix in info.Prefixes)
                {
                    if (found || prefix.PatchMethod.DeclaringType != typeof(MountLimbEfficiency) ||
                        prefix.PatchMethod.Name != nameof(Prefix))
                    {
                        BlockedBy = Describe(target, prefix);
                        return;
                    }
                    found = true;
                }

                var other = ExtraPatch(info);
                if (other != null)
                {
                    BlockedBy = Describe(target, other);
                    return;
                }
                foreach (var patch in info.Transpilers)
                {
                    if (Body != null || !IsKnownBodyReplacement(patch))
                    {
                        BlockedBy = Describe(target, patch);
                        return;
                    }
                    Body = patch.PatchMethod.DeclaringType.GetMethod("ReplacedBody",
                        BindingFlags.Public | BindingFlags.Static, null, [typeof(Pawn)], null)
                        ?.CreateDelegate<Func<Pawn, BodyDef>>();
                    if (Body == null)
                    {
                        BlockedBy = Describe(target, patch);
                        return;
                    }
                }
                BlockedBy = CheckTraversal(connected) ?? CheckTraversal(hasChild) ?? CheckTraversal(children);
            }

            // 已核对这个 HAR 模块的 BodyReferenceTranspiler：只把 Pawn.RaceProps.body
            // 换为 ReplacedBody(pawn)。必须逐次调用它，外星人的身体可随成长阶段变化。
            // 未核验版本或其他改写一律保留完整的原方法，不能只凭补丁名放行。
            private static bool IsKnownBodyReplacement(HarmonyLib.Patch patch) =>
                patch.owner == "rimworld.erdelf.alien_race.main" &&
                patch.PatchMethod.DeclaringType?.FullName == "AlienRace.HarmonyPatches" &&
                patch.PatchMethod.Name == "BodyReferenceTranspiler" &&
                patch.PatchMethod.Module.ModuleVersionId == new Guid("d73c75f3-a94e-45ae-ac61-1266bbd0f6a7");

            private static HarmonyLib.Patch ExtraPatch(HarmonyLib.Patches info) =>
                First(info.Postfixes) ?? First(info.Finalizers) ?? First(info.InnerPrefixes) ??
                First(info.InnerPostfixes) ?? First(info.InnerFinalizers);

            private static HarmonyLib.Patch First(IReadOnlyList<HarmonyLib.Patch> patches) =>
                patches.Count != 0 ? patches[0] : null;

            private static string CheckTraversal(MethodInfo method)
            {
                var info = HarmonyLib.Harmony.GetPatchInfo(method);
                if (info == null) return null;
                var patch = First(info.Prefixes) ?? First(info.Transpilers) ?? ExtraPatch(info);
                return patch == null ? null : Describe(method, patch);
            }

            private static string Describe(MethodInfo method, HarmonyLib.Patch patch) =>
                $"{method.DeclaringType.Name}.{method.Name} / {patch.owner} / {patch.PatchMethod.DeclaringType?.FullName}.{patch.PatchMethod.Name}";
        }

        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(HediffSet diffSet, BodyPartTagDef limbCoreTag, BodyPartTagDef limbSegmentTag,
            BodyPartTagDef limbDigitTag, float appendageWeight, ref float functionalPercentage,
            System.Collections.Generic.List<PawnCapacityUtility.CapacityImpactor> impactors, ref float __result)
        {
            if (activeSet == null || !ReferenceEquals(diffSet, activeSet)) return true;
            if (impactors != null || limbCoreTag == null || limbSegmentTag == null || limbDigitTag == null)
            {
                PerfMonitor.Add(PerfCounter.LimbFallback);
                return true;
            }

            PerfMonitor.Add(PerfCounter.LimbFast);
            var pawn = diffSet.pawn;
            var resolveBody = activeBody;
            if (resolveBody != null) PerfMonitor.Add(PerfCounter.LimbHarFast);
            var body = resolveBody == null ? pawn.RaceProps.body : resolveBody(pawn);
            var cores = body.GetPartsWithTag(limbCoreTag);
            float total = 0f;
            int count = 0, working = 0;
            foreach (var core in cores)
            {
                float value = PawnCapacityUtility.CalculateImmediatePartEfficiencyAndRecord(diffSet, core);
                // GetConnectedParts 从最高的连续节段父节点起，按原列表顺序深度优先遍历。
                var root = core;
                while (root.parent != null && root.parent.def.tags.Contains(limbSegmentTag))
                    root = root.parent;
                MultiplySegments(diffSet, root, limbSegmentTag, ref value);

                // GetChildParts 包含根本身。与 Enumerable.Average(float) 相同，先用 double 累加。
                double sum = 0;
                int digits = 0;
                SumDigits(diffSet, core, limbDigitTag, ref sum, ref digits);
                if (digits > 0)
                    value = Mathf.Lerp(value, value * (float)(sum / digits), appendageWeight);
                total += value;
                count++;
                if (value > 0f) working++;
            }
            functionalPercentage = count == 0 ? 0f : (float)working / count;
            __result = count == 0 ? 0f : total / count;
            return false;
        }

        private static void MultiplySegments(HediffSet set, BodyPartRecord part, BodyPartTagDef tag, ref float value)
        {
            if (part.def.tags.Contains(tag))
                value *= PawnCapacityUtility.CalculateImmediatePartEfficiencyAndRecord(set, part);
            for (int i = 0; i < part.parts.Count; i++)
                MultiplySegments(set, part.parts[i], tag, ref value);
        }

        private static void SumDigits(HediffSet set, BodyPartRecord part, BodyPartTagDef tag, ref double sum, ref int count)
        {
            if (part.def.tags.Contains(tag))
            {
                sum += PawnCapacityUtility.CalculateImmediatePartEfficiencyAndRecord(set, part);
                count++;
            }
            for (int i = 0; i < part.parts.Count; i++)
                SumDigits(set, part.parts[i], tag, ref sum, ref count);
        }
    }
}
