#nullable enable
using HarmonyLib;
using QING_Traits.PatchSystem;
using Verse;

namespace QING_Traits;

// 在原版处理完装备和真实人格的增减后读取当前主手。类级补丁由装配器统一注册。
[QingPatchOwner("Trait")]
[HarmonyPatch(typeof(Pawn_EquipmentTracker))]
internal static class Patch_SoulforgerEquipment
{
    [HarmonyPostfix, HarmonyPatch(nameof(Pawn_EquipmentTracker.Notify_EquipmentAdded))]
    private static void Added(Pawn_EquipmentTracker __instance) => SoulforgerUtility.Refresh(__instance.pawn);

    [HarmonyPostfix, HarmonyPatch(nameof(Pawn_EquipmentTracker.Notify_EquipmentRemoved))]
    private static void Removed(Pawn_EquipmentTracker __instance) => SoulforgerUtility.Refresh(__instance.pawn);
}
