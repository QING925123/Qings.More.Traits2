#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>仅阻止复制与广播。不同角色可以通过正常途径分别获得同一特性。</summary>
public sealed class TraitUniqueExtension : DefModExtension { }

internal static class TraitCopyPolicy
{
    internal static bool IsUnique(TraitDef? def) => def?.HasModExtension<TraitUniqueExtension>() == true;

    internal static bool CanCopy(TraitDef? def) =>
        def != null && !TraitAvailability.IsInternal(def) && !IsUnique(def);

    internal static void Reject() =>
        Messages.Message("QING_Unique_NoCopy".Translate(), MessageTypeDefOf.RejectInput);
}

// Scribe 的对象回调顺序不固定。交叉引用恢复后按存档隔离任务，在特性重扫前先处理建筑，再处理插槽。
internal sealed class UniqueCopyMigration
{
    private static readonly ConditionalWeakTable<Game, UniqueCopyMigration> Pending = new();
    private readonly List<Action> broadcasts = [];
    private readonly List<Action> slots = [];

    internal static void Schedule(Action cleanup, bool broadcast = false)
    {
        if (Current.Game is not { } game) return;
        var queue = Pending.GetValue(game, static _ => new UniqueCopyMigration());
        (broadcast ? queue.broadcasts : queue.slots).Add(cleanup);
    }

    internal static void Run()
    {
        if (Current.Game is not { } game || !Pending.TryGetValue(game, out var queue)) return;
        Pending.Remove(game);
        foreach (var cleanup in queue.broadcasts) cleanup();
        foreach (var cleanup in queue.slots) cleanup();
    }
}
