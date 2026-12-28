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
    /// 两条查询共用注册表。后台线程只读已有快照，未命中时保留原版结果。
    /// </summary>
    internal static class WaterStridingUtility
    {
        public static int? FindWaterCellCost(Pawn pawn, TerrainDef terrain)
        {
            QING_WaterStridingRegistry.TryGetCellCost(pawn, terrain, out int? cost);
            return cost;
        }

        public static bool ShouldIgnoreSoakingWet(Pawn pawn, TerrainDef terrain)
        {
            QING_WaterStridingRegistry.TryShouldIgnoreSoakingWet(pawn, terrain, out bool ignore);
            return ignore;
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
