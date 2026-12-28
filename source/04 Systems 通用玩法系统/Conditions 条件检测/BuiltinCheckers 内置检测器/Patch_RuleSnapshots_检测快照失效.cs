using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

// 生成、移除和换阵营均更新建筑列表。只看列表长度会漏掉同刻等量替换。
[HarmonyPatch(typeof(ListerBuildings), nameof(ListerBuildings.Add))]
[QingPatchOwner("Event")]
internal static class BuildingListAddedPatch
{
    [HarmonyPostfix]
    internal static void Postfix() => ColonyBuildingChecker.Invalidate();
}

[HarmonyPatch(typeof(ListerBuildings), nameof(ListerBuildings.Remove))]
[QingPatchOwner("Event")]
internal static class BuildingListRemovedPatch
{
    [HarmonyPostfix]
    internal static void Postfix() => ColonyBuildingChecker.Invalidate();
}

// 正常完成复用事件计数器的 FinishProject 后缀，开发模式清空进度另行通知。
[HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.ResetAllProgress))]
[QingPatchOwner("Event")]
internal static class ResearchResetSnapshotPatch
{
    [HarmonyPostfix]
    internal static void Postfix() => ResearchProgressChecker.Invalidate();
}
