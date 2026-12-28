#nullable enable
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.PatchSystem;

// 原版对零产量仍有最少一件的保底。仅在高压钻掘者完成开采时跳过生成。
[HarmonyPatch(typeof(Mineable), "TrySpawnYield", typeof(Map), typeof(bool), typeof(Pawn))]
[QingPatchOwner("Trait")]
internal static class Patch_HighPressureMiningYield
{
    [HarmonyPrefix]
    private static bool Prefix(Pawn? pawn) => pawn == null ||
        !Ability_ToggleMode.IsActive(pawn, QING_TraitsDefOf.QING_HighPressureDrill);
}
