using System.Collections.Generic;
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits;

// 健康栏按 UIGroupKey 分组。仅接管探索足迹这一行，伤情仍交给原版战斗日志。
[QingPatchOwner("Trait")]
[HarmonyPatch(typeof(HealthCardUtility), "CanEntryBeClicked")]
internal static class ExplorationClickable
{
    internal static Hediff_Exploration Entry(IEnumerable<Hediff> diffs)
    {
        if (diffs is IList<Hediff> list) return list.Count == 1 ? list[0] as Hediff_Exploration : null;
        foreach (var item in diffs)
            if (item is Hediff_Exploration entry) return entry;
        return null;
    }

    public static void Postfix(IEnumerable<Hediff> diffs, ref bool __result)
    {
        if (!__result && Entry(diffs) != null) __result = true;
    }
}

[QingPatchOwner("Trait")]
[HarmonyPatch(typeof(HealthCardUtility), "EntryClicked")]
internal static class ExplorationOpen
{
    public static bool Prefix(IEnumerable<Hediff> diffs)
    {
        if (ExplorationClickable.Entry(diffs) is not { } entry) return true;
        entry.OpenJournal();
        return false;
    }
}
