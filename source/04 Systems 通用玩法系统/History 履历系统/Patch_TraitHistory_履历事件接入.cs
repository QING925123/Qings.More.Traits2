using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.History;

using HarmonyLib;
using QING_Traits.PatchSystem;

/// <summary>已在地图上的招募对象不会再次 SpawnSetup，补记当前所在地与已有关系。</summary>
[HarmonyPatch(typeof(Pawn), nameof(Pawn.SetFaction))]
[QingPatchOwner("Event")]
internal static class HistoryRecruitPatch
{
    public static void Postfix(Pawn __instance, Faction newFaction, bool __runOriginal)
    {
        if (!__runOriginal || Current.ProgramState != ProgramState.Playing || newFaction != Faction.OfPlayer ||
            !GameComponent_TraitHistory.Eligible(__instance)) return;
        var history = GameComponent_TraitHistory.Instance;
        if (__instance.Spawned) history?.Visit(__instance, __instance.Map);
        history?.SeedBonds(__instance);
    }
}

// Destroy 也可能表示可复活的尸体。只有原版已真正 Discard 才清理编号。
[HarmonyPatch(typeof(Pawn), nameof(Pawn.Discard))]
[QingPatchOwner("Event")]
internal static class HistoryDiscardPatch
{
    public static void Postfix(Pawn __instance)
    {
        if (__instance.Discarded && __instance.RaceProps.Humanlike)
            GameComponent_TraitHistory.Instance?.Forget(__instance.thingIDNumber);
    }
}

[HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.TryRemoveDirectRelation))]
[QingPatchOwner("Event")]
internal static class HistoryBondRemovalPatch
{
    public static void Postfix(Pawn ___pawn, PawnRelationDef def, Pawn otherPawn, bool __result, bool __runOriginal)
    {
        if (!__runOriginal || !__result || def != PawnRelationDefOf.Bond || Current.ProgramState != ProgramState.Playing) return;
        var owner = ___pawn.RaceProps.Animal ? otherPawn : ___pawn;
        var animal = owner == ___pawn ? otherPawn : ___pawn;
        GameComponent_TraitHistory.Instance?.Bond(owner, animal, lost: true);
        BestFriend.RelationChanged(owner, animal);
    }
}

// 只同步已初始化的索引，原版 Add 内可能先触发 Quest.End。
[HarmonyPatch(typeof(QuestManager), nameof(QuestManager.Add))]
[QingPatchOwner("Event")]
internal static class HistoryQuestAddedPatch
{
    [HarmonyPostfix]
    public static void Postfix(QuestManager __instance, Quest quest) =>
        GameComponent_TraitHistory.Instance?.Quests.Added(__instance.QuestsListForReading, quest);
}

// 隐藏可能晚于结算，清理结束后用最终可见性修正统计。
[HarmonyPatch(typeof(Quest), nameof(Quest.CleanupQuestParts))]
[QingPatchOwner("Event")]
internal static class HistoryQuestCleanupPatch
{
    [HarmonyPostfix]
    public static void Postfix(Quest __instance)
    {
        if (__instance.hiddenInUI) GameComponent_TraitHistory.Instance?.Quests.Changed(__instance);
    }
}

[HarmonyPatch(typeof(QuestManager), nameof(QuestManager.Remove))]
[QingPatchOwner("Event")]
internal static class HistoryQuestRemovalPatch
{
    [HarmonyPostfix]
    public static void Postfix(QuestManager __instance, Quest quest) =>
        GameComponent_TraitHistory.Instance?.Quests.Removed(__instance.QuestsListForReading, quest);
}
