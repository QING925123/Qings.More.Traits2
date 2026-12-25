using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 「水面行走」补丁共用工具
    ///
    /// 性能约定：本类所有方法均为**零堆分配**的手写 for 循环遍历，
    /// 不使用 LINQ / 委托 / 闭包，因为它会被寻路热路径高频调用。
    /// 同时刻意不使用静态缓存 —— 缓存需要与 Hediff 增删保持同步，
    /// 而遍历 hediffSet.hediffs（通常 &lt; 30 项）的成本远低于缓存失同步的风险。
    /// </summary>
    internal static class WaterStridingUtility
    {
        /// <summary>
        /// 查找 Pawn 身上适用于目标地形的**最小**水格移动代价
        /// </summary>
        /// <param name="pawn">目标 Pawn，可为 null</param>
        /// <param name="terrain">
        /// 目标格子的地形。传 null 表示「Pawn 级查询」：
        /// 此时只有 AnyWater（全水域生效）组件参与，
        /// 因为原版 Pawn.WaterCellCost 是 Pawn 级属性，无法逐格区分深浅水。
        /// </param>
        /// <returns>最小的水格代价；不存在适用组件时返回 null</returns>
        public static int? FindWaterCellCost(Pawn pawn, TerrainDef terrain)
        {
            if (pawn == null)
                return null;

            // 优化：先走注册表 O(1) 查表（未命中说明读档后尚未自愈，回退全扫并回填）
            if (QING_WaterStridingRegistry.TryGetCellCost(pawn, terrain, out int? cached))
                return cached;

            // 防御性空值检查：health / hediffSet / hediffs 任一为 null 都直接退出
            var hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null)
                return null;

            int? best = null;

            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is not HediffWithComps hediff)
                    continue;

                var comps = hediff.comps;
                if (comps == null)
                    continue;

                for (int j = 0; j < comps.Count; j++)
                {
                    if (comps[j] is not HediffComp_QING_WaterStriding striding)
                        continue;

                    if (terrain == null)
                    {
                        // Pawn 级查询：只有 AnyWater 组件能代表「整个水域」
                        if (!striding.UsesVanillaWaterCellCostChannel)
                            continue;
                    }
                    else if (!QING_TerrainUtility.MatchesWaterFilter(terrain, striding.WaterDepthFilter))
                    {
                        // 逐格查询：水深不匹配则跳过
                        continue;
                    }

                    int cost = striding.WaterCellCost;

                    // 多个组件同时存在时取最小值（对佩戴者更有利，也符合项目既有约定）
                    if (!best.HasValue || cost < best.Value)
                        best = cost;
                }
            }

            QING_WaterStridingRegistry.Rebuild(pawn);
            return best;
        }

        /// <summary>
        /// 判断 Pawn 在指定水地形上是否应免疫「湿身」心情
        /// 命中条件：存在 IgnoreSoakingWet=true 且水深过滤器与当前地形匹配的组件
        /// </summary>
        public static bool ShouldIgnoreSoakingWet(Pawn pawn, TerrainDef terrain)
        {
            if (pawn == null || terrain == null)
                return false;

            if (QING_WaterStridingRegistry.TryShouldIgnoreSoakingWet(pawn, terrain, out bool cached))
                return cached;

            var hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null)
                return false;

            bool result = false;
            for (int i = 0; i < hediffs.Count && !result; i++)
            {
                if (hediffs[i] is not HediffWithComps hediff)
                    continue;

                var comps = hediff.comps;
                if (comps == null)
                    continue;

                for (int j = 0; j < comps.Count; j++)
                {
                    if (comps[j] is not HediffComp_QING_WaterStriding striding)
                        continue;

                    if (!striding.IgnoreSoakingWet)
                        continue;

                    if (QING_TerrainUtility.MatchesWaterFilter(terrain, striding.WaterDepthFilter))
                    {
                        result = true;
                        break;
                    }
                }
            }

            QING_WaterStridingRegistry.Rebuild(pawn);
            return result;
        }
    }

    /// <summary>
    /// 补丁点 1：接管原版水格代价通道
    /// 目标：<c>Pawn.WaterCellCost</c>（属性 Getter）
    ///
    /// 原版 Getter 优先级：飞行(1) &gt; 基因 &gt; 种族 &gt; 游泳(1) &gt; null
    /// 本补丁与原有取值**取较小值**：
    ///   - 飞行/游泳单位本来就是 1，不受影响
    ///   - 基因/种族给了更慢的代价时，允许本模组组件提供更快的代价
    ///
    /// 打通这条通道后，原版的以下链路会自动生效，无需额外补丁：
    ///   Pawn.WaterCellCost → PathFinderCostTuning.For(Pawn).costWater
    ///                      → PathGridJob.CostForCell（水域感知惩罚 +180 也会被跳过）
    /// </summary>
    [HarmonyPatch(typeof(Pawn))]
    [HarmonyPatch(nameof(Pawn.WaterCellCost), MethodType.Getter)]
    [QingPatchOwner("Trait")]
    internal static class Patch_水面行走_原版水格代价通道
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance, ref int? __result)
        {
            int? cost = WaterStridingUtility.FindWaterCellCost(__instance, null);
            if (!cost.HasValue)
                return;

            if (!__result.HasValue || cost.Value < __result.Value)
                __result = cost;
        }
    }

    /// <summary>
    /// 补丁点 2：逐格移动代价覆盖（用于区分深浅水）
    /// 目标：<c>Pawn_PathFollower.GetPawnCellBaseCostOverride(Pawn, IntVec3)</c>
    ///
    /// 原版实现：目标格是水且 WaterCellCost 有值 → 返回该值作为**格子基础代价**。
    /// 本补丁在此之后按「当前格子的实际水深」重新匹配组件，
    /// 从而支持 ShallowOnly / DeepOnly 这类需要逐格判断的配置。
    ///
    /// ⚠ 只覆盖「基础代价」，不覆写最终结果：
    ///   原版仍会在此基础上继续叠加建筑代价、地形 tag 移速修正、
    ///   450 上限、紧急度倍率等规则，因此不会像粗暴覆写 __result 那样破坏寻路。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_PathFollower))]
    [HarmonyPatch(nameof(Pawn_PathFollower.GetPawnCellBaseCostOverride))]
    [QingPatchOwner("Trait")]
    internal static class Patch_水面行走_逐格移动耗时
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn pawn, IntVec3 c, ref int? __result)
        {
            Map map = pawn?.Map;
            if (map == null || !c.InBounds(map))
                return;

            // 快速门控：陆地格直接退出（本方法在寻路时每格都会调用，必须尽早返回）
            TerrainDef terrain = c.GetTerrain(map);
            if (!QING_TerrainUtility.IsWater(terrain))
                return;

            int? cost = WaterStridingUtility.FindWaterCellCost(pawn, terrain);
            if (!cost.HasValue)
                return;

            if (!__result.HasValue || cost.Value < __result.Value)
                __result = cost;
        }
    }

    /// <summary>
    /// 补丁点 3：湿身心情免疫
    /// 目标：<c>Pawn_MindState.CanGainGainThoughtNow(ThoughtDef)</c>（private 方法）
    ///
    /// 原版 Pawn_MindState.MindStateTickInterval 每 120 tick 检查一次：
    ///   if (CanGainGainThoughtNow(terrain.traversedThought)) TryGainMemoryFast(...)
    /// 而浅水地形（WaterBase.traversedThought）会赋予 ThoughtDefOf.SoakingWet。
    /// 本补丁在「佩戴者站在生效范围内的水格上」时返回 false，阻止湿身记忆生成。
    ///
    /// 注意：仅拦截 SoakingWet，天气思想等其他分支完全不受影响。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_MindState))]
    [HarmonyPatch("CanGainGainThoughtNow")]
    [QingPatchOwner("Trait")]
    internal static class Patch_水面行走_湿身心情免疫
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn_MindState __instance, ThoughtDef thought, ref bool __result)
        {
            // 只处理湿身心情，其余思想放行
            if (thought != ThoughtDefOf.SoakingWet)
                return true;

            Pawn pawn = __instance?.pawn;
            if (pawn == null || !pawn.Spawned)
                return true;

            Map map = pawn.Map;
            if (map == null || !pawn.Position.InBounds(map))
                return true;

            TerrainDef terrain = pawn.Position.GetTerrain(map);
            if (!QING_TerrainUtility.IsWater(terrain))
                return true;

            if (!WaterStridingUtility.ShouldIgnoreSoakingWet(pawn, terrain))
                return true;

            // 命中豁免：判定为「不可获得该思想」，跳过原方法
            __result = false;
            return false;
        }
    }
}
