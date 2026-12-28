using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

public sealed class Building_SupplyCabinet : Building_Storage
{
    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        var oversizedStacks = new List<Thing>();
        foreach (IntVec3 cell in this.OccupiedRect())
        {
            foreach (Thing thing in cell.GetThingList(Map))
            {
                if (thing.stackCount > thing.def.stackLimit && SupplyCabinetStacks.UsesExtendedLimit(thing.def))
                    oversizedStacks.Add(thing);
            }
        }

        base.DeSpawn(mode);

        foreach (Thing thing in oversizedStacks)
        {
            if (thing.Spawned)
                SupplyCabinetStacks.UnpackExcess(thing);
        }
    }
}

internal static class SupplyCabinetStacks
{
    internal const int CabinetStackLimit = 500;

    internal static bool UsesExtendedLimit(ThingDef def) =>
        def.defName is "QING_TraitModificationData" or "QING_AdvancedDataLogging";

    internal static bool IsCabinetCell(IntVec3 cell, Map map) =>
        map.haulDestinationManager.SlotGroupAt(cell)?.parent is Building_SupplyCabinet;

    internal static int GetStackLimit(Thing thing) =>
        thing.Spawned ? GetStackLimitAt(thing, thing.Position, thing.Map) : thing.def.stackLimit;

    internal static int GetStackLimitAt(Thing thing, IntVec3 cell, Map map) =>
        UsesExtendedLimit(thing.def) && IsCabinetCell(cell, map) ? CabinetStackLimit : thing.def.stackLimit;

    internal static void UnpackExcess(Thing thing)
    {
        Map map = thing.Map;
        IntVec3 cell = thing.Position;
        while (thing.stackCount > thing.def.stackLimit)
        {
            Thing overflow = thing.SplitOff(System.Math.Min(thing.def.stackLimit, thing.stackCount - thing.def.stackLimit));
            GenSpawn.Spawn(overflow, cell, map);
        }
    }
}
