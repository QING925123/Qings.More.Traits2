using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits;

[HarmonyPatch]
[QingPatchOwner("Content")]
internal static class SupplyCabinetStackLimitPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ThingUtility), nameof(ThingUtility.TryAbsorbStackNumToTake));
        yield return AccessTools.Method(typeof(StoreUtility), "NoStorageBlockersIn");
        yield return AccessTools.Method(typeof(GenPlace), "PlaceSpotQualityAt");
        yield return AccessTools.Method(typeof(GenPlace), "SplitAndSpawnOneStackOnCell");
        yield return AccessTools.Method(typeof(GenPlace), nameof(GenPlace.HaulPlaceBlockerIn));
    }

    // Keep the original capacity and pathing checks. Only change the limit read
    // for a candidate stack whose actual storage cell belongs to this cabinet.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var codes = instructions.ToList();
        FieldInfo thingDef = AccessTools.Field(typeof(Thing), nameof(Thing.def));
        FieldInfo limit = AccessTools.Field(typeof(ThingDef), nameof(ThingDef.stackLimit));
        MethodInfo effectiveLimit = AccessTools.Method(typeof(SupplyCabinetStacks), nameof(SupplyCabinetStacks.GetStackLimit));
        int replacements = 0;
        bool hasDestination = original.Name == "SplitAndSpawnOneStackOnCell";
        if (hasDestination)
            effectiveLimit = AccessTools.Method(typeof(SupplyCabinetStacks), nameof(SupplyCabinetStacks.GetStackLimitAt));

        for (int i = 0; i < codes.Count - 1; i++)
        {
            if (!codes[i].LoadsField(thingDef) || !codes[i + 1].LoadsField(limit))
                continue;

            codes[i].opcode = OpCodes.Nop;
            codes[i].operand = null;
            codes[i + 1].opcode = OpCodes.Call;
            codes[i + 1].operand = effectiveLimit;
            if (hasDestination)
            {
                codes[i].opcode = OpCodes.Ldarg_1;
                codes.Insert(++i, new CodeInstruction(OpCodes.Ldarg_3));
            }
            replacements++;
        }

        if (replacements == 0)
            throw new InvalidOperationException($"No stack-limit reads found in {original.DeclaringType}.{original.Name}.");

        return codes;
    }
}

[HarmonyPatch(typeof(GridsUtility), nameof(GridsUtility.GetItemStackSpaceLeftFor))]
[QingPatchOwner("Content")]
internal static class SupplyCabinetHaulCapacityPatch
{
    private static void Postfix(IntVec3 c, Map map, ThingDef itemDef, ref int __result)
    {
        if (!SupplyCabinetStacks.UsesExtendedLimit(itemDef) || !SupplyCabinetStacks.IsCabinetCell(c, map))
            return;

        int slots = c.GetMaxItemsAllowedInCell(map);
        int free = 0;
        foreach (Thing thing in c.GetThingList(map))
        {
            if (thing.def.category != ThingCategory.Item)
                continue;

            slots--;
            if (thing.def == itemDef)
                free += Math.Max(SupplyCabinetStacks.CabinetStackLimit - thing.stackCount, 0);
        }

        __result = free + Math.Max(slots, 0) * SupplyCabinetStacks.CabinetStackLimit;
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.SpawnSetup))]
[QingPatchOwner("Content")]
internal static class SupplyCabinetSpawnPatch
{
    private static void Prefix(Thing __instance, out int __state)
    {
        __state = 0;
        if (__instance.stackCount <= __instance.def.stackLimit || !SupplyCabinetStacks.UsesExtendedLimit(__instance.def))
            return;

        // Vanilla SpawnSetup truncates against the global Def limit.
        __state = __instance.stackCount;
        __instance.stackCount = __instance.def.stackLimit;
    }

    private static void Postfix(Thing __instance, bool respawningAfterLoad, int __state)
    {
        if (__state == 0)
            return;

        __instance.stackCount = __state;
        // The cabinet may be registered after its contents during loading.
        if (!respawningAfterLoad && __instance.Spawned &&
            !SupplyCabinetStacks.IsCabinetCell(__instance.Position, __instance.Map))
            SupplyCabinetStacks.UnpackExcess(__instance);
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.PostMapInit))]
[QingPatchOwner("Content")]
internal static class SupplyCabinetLoadedStackPatch
{
    private static void Postfix(Thing __instance)
    {
        if (__instance.stackCount > __instance.def.stackLimit && __instance.Spawned &&
            SupplyCabinetStacks.UsesExtendedLimit(__instance.def) &&
            !SupplyCabinetStacks.IsCabinetCell(__instance.Position, __instance.Map))
            SupplyCabinetStacks.UnpackExcess(__instance);
    }
}
