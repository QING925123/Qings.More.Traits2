using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits.Patches;

[HarmonyPatch(typeof(FishingUtility), nameof(FishingUtility.GetCatchesFor))]
[QingPatchOwner("Content")]
internal static class Patch_FishChorus
{
    [HarmonyPrepare]
    private static bool Prepare() => ModsConfig.OdysseyActive;

    [HarmonyPostfix]
    private static void Postfix(Pawn pawn, IntVec3 cell, bool animalFishing, bool rare, List<Thing> __result)
    {
        // 原版沿用同一个临时列表。只在普通收获上追加，让原版负责放置、负面事件与扣减种群。
        if (animalFishing || rare || pawn?.IsColonist != true || !pawn.Spawned ||
            __result == null || __result.Count != 1) return;
        Map map = pawn.Map;
        WaterBody body = cell.GetWaterBody(map);
        if (body == null || !map.GetComponent<MapComponent_FishChorus>().Covers(cell, body)) return;

        Thing fish = __result[0];
        int remaining = (int)map.waterBodyTracker.FishPopulationAt(cell) - fish.stackCount;
        if (remaining <= 0) return;
        if (fish.def != ThingDefOf.Fish_Toxfish && Rand.Chance(0.1f) &&
            body.UncommonFish.TryRandomElement(out ThingDef special))
        {
            __result.Add(ThingMaker.MakeThing(special));
            remaining--;
        }

        fish.stackCount += ExtraFish(fish.stackCount, remaining, fish.def.stackLimit);
    }

    internal static int ExtraFish(int count, int remaining, int stackLimit) =>
        Math.Max(0, Math.Min(remaining, Math.Min((count + 3) / 4, stackLimit - count)));
}
