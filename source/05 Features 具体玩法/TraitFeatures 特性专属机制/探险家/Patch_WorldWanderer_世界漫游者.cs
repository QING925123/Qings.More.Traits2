#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits;

/// <summary>按当前名单判定一次团队加成。分队预估必须覆盖原商队，连不享受加成的那一队也要覆盖。</summary>
internal static class WorldWanderer
{
    // null 表示实际行程。预估可以嵌套，离开原版方法时由 Finalizer 恢复上层判定。
    [ThreadStatic] internal static bool? Preview;

    internal static bool Active(List<Pawn>? members)
    {
        if (members == null) return false;
        foreach (var member in members)
            if (member != null && !member.Dead && Hediff_Exploration.For(member)?.WorldWanderer == true &&
                QING_TraitCache.HasTrait(member, "QING_TXJ"))
                return true;
        return false;
    }

    internal static int TravelTicks(int ticks, bool shuttle, List<Pawn>? members)
    {
        if (shuttle || ticks <= 1 || !Active(members)) return ticks;
        // 速度提高一半等价于耗时缩短三分之一。原版使用整数 tick。
        return Math.Max(1, (int)Math.Round(ticks / 1.5));
    }
}

// 编队、拆队、路线规划和实际行进都落到这个最内层重载，只结算一次。
[QingPatchOwner("Trait")]
[HarmonyPatch(typeof(CaravanTicksPerMoveUtility), nameof(CaravanTicksPerMoveUtility.GetTicksPerMove),
    typeof(List<Pawn>), typeof(float), typeof(float), typeof(bool), typeof(StringBuilder))]
internal static class WorldWandererSpeed
{
    public static void Postfix(List<Pawn> pawns, bool isShuttle, StringBuilder? explanation, ref int __result)
    {
        int ticks = WorldWanderer.TravelTicks(__result, isShuttle, pawns);
        if (ticks == __result) return;
        __result = ticks;
        if (explanation == null) return;
        explanation.AppendLine();
        explanation.Append("QING_Explorer_WandererSpeed".Translate((60000f / ticks).ToString("0.#")).ToString());
    }
}

// 只改变饥饿增长，不改食物本身的营养、进食份量或采集产量。原版动物也走此入口。
[QingPatchOwner("Trait")]
[HarmonyPatch(typeof(Need_Food), nameof(Need_Food.FoodFallPerTickAssumingCategory), typeof(HungerCategory), typeof(bool))]
internal static class WorldWandererHunger
{
    public static void Postfix(Pawn ___pawn, bool ignoreMalnutrition, ref float __result)
    {
        if (__result <= 0f || ___pawn == null) return;
        // 口粮模拟和自动选粮均显式忽略营养不良。实际需求始终读取真实商队。
        bool? preview = ignoreMalnutrition ? WorldWanderer.Preview : null;
        if (preview ?? (!___pawn.Spawned && WorldWanderer.Active(___pawn.GetCaravan()?.PawnsListForReading)))
            __result *= 0.75f;
    }
}

// 原版按每名成员的饱食持续时间模拟食物可用天数，不能直接把最终天数乘以固定系数。
[QingPatchOwner("Trait")]
[HarmonyPatch(typeof(DaysWorthOfFoodCalculator), nameof(DaysWorthOfFoodCalculator.ApproxDaysWorthOfFood),
    typeof(List<Pawn>), typeof(List<ThingDefCount>), typeof(PlanetTile), typeof(IgnorePawnsInventoryMode),
    typeof(Faction), typeof(WorldPath), typeof(float), typeof(int), typeof(bool))]
internal static class WorldWandererFoodEstimate
{
    public static void Prefix(List<Pawn> pawns, out bool? __state)
    {
        __state = WorldWanderer.Preview;
        WorldWanderer.Preview = WorldWanderer.Active(pawns);
    }

    public static void Finalizer(bool? __state) => WorldWanderer.Preview = __state;
}

// 自动装粮还会在天数模拟之外直接调用 AddFoodItem，须使用本次勾选的成员。
[QingPatchOwner("Trait")]
[HarmonyPatch(typeof(Dialog_FormCaravan), "SelectApproximateBestTravelSupplies")]
internal static class WorldWandererSupplies
{
    public static void Prefix(Dialog_FormCaravan __instance, out bool? __state)
    {
        __state = WorldWanderer.Preview;
        WorldWanderer.Preview = WorldWanderer.Active(TransferableUtility.GetPawnsFromTransferables(__instance.transferables));
    }

    public static void Finalizer(bool? __state) => WorldWanderer.Preview = __state;
}
