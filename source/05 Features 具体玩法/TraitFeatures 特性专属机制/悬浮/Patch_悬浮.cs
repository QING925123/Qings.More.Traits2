using HarmonyLib;
using Verse;
using Verse.AI;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 「悬浮」补丁点：地形移动消耗豁免
    /// 目标：<c>Pawn_PathFollower.GetPawnCellBaseCostOverride(Pawn, IntVec3)</c>
    ///
    /// 原版该方法是官方为「格子基础代价覆盖」预留的通道，返回值会被
    /// <c>PathGrid.CalculatedCostAt(c, ..., baseCostOverride)</c> 消费：
    ///
    ///     if (baseCostOverride.HasValue) num = baseCostOverride.Value;
    ///     else if (!def.flying)          num = terrainDef.pathCost;
    ///
    /// 因此在这里注入**只顶替地形 pathCost 这一项**，下游全部保留：
    ///   - 建筑（edifice.PathWalkCostFor）
    ///   - 地形 tag 移速修正（moveSpeedFactorByTerrainTag）
    ///   - 积雪 / 沙尘的 MovementTicksAddOn
    ///   - 双门 +45 惩罚
    ///   - 450 tick 上限
    ///   - 工作紧急度倍率（Amble / Walk / Sprint）
    ///
    /// ⚠ 刻意不覆写 <c>CostToMoveIntoCell</c> 的最终结果：
    ///   VEF 在 Alpha Genes 的 AG_Hover 里就是这么做的，副作用是悬停单位
    ///   永远以最高速移动、无视建筑代价与紧急度倍率。本补丁不采用该写法。
    ///
    /// ⚠ 硬锁不受影响：
    ///   原版在读取 baseCostOverride **之前**就对 Impassable 地形（墙体 /
    ///   深水 / 山体）直接 return 10000，因此「悬浮」同样无法穿墙或跨深水。
    ///
    /// 性能：寻路时每个格子都会调用本方法，故此处只做一次
    ///   <see cref="QING_HoverRegistry.TryGetCellCost"/> 的 O(1) 字典查表，
    ///   未命中立即返回，绝不遍历 hediffSet。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_PathFollower))]
    [HarmonyPatch(nameof(Pawn_PathFollower.GetPawnCellBaseCostOverride))]
    [QingPatchOwner("Trait")]
    internal static class Patch_悬浮_地形移动消耗
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn pawn, IntVec3 c, ref int? __result)
        {
            Map map = pawn?.Map;
            if (map == null || !c.InBounds(map))
                return;

            // 快速门控：不在悬浮名单上的 Pawn 直接放行（绝大多数调用走这一条）
            if (!QING_HoverRegistry.TryGetCellCost(pawn, out int hoverCost))
                return;

            TerrainDef terrain = c.GetTerrain(map);
            if (terrain == null)
                return;

            // 不可通行地形（墙体 / 深水 / 山体）不参与：原版已在上游硬锁为 10000
            if (terrain.passability == Traversability.Impassable)
                return;

            // 与水面行走等其他来源取最小值，互不冲突
            if (!__result.HasValue || hoverCost < __result.Value)
                __result = hoverCost;
        }
    }
}