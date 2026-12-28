#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.History;

/// <summary>按可见范围与接受人汇总原版仍保存的结算。查询只访问选中任务类型，不遍历任务历史。</summary>
internal sealed class QuestHistoryIndex
{
    internal struct Totals
    {
        internal int Success, Failure, Distinct;

        internal void Adjust(bool success, int delta)
        {
            if (success) Success += delta;
            else Failure += delta;
        }
    }

    private sealed class Group
    {
        internal Totals All;
        internal readonly Dictionary<QuestScriptDef, Totals> ByRoot = new();

        internal void Adjust(QuestScriptDef root, bool won, int delta)
        {
            All.Adjust(won, delta);
            ByRoot.TryGetValue(root, out var n);
            // 同类最后一次成功被移除时，即使仍有失败记录，也应撤销该种类。
            if (won && n.Success == (delta == 1 ? 0 : 1)) All.Distinct += delta;
            n.Adjust(won, delta);
            if (n.Success == 0 && n.Failure == 0) ByRoot.Remove(root);
            else ByRoot[root] = n;
        }
    }

    // 用结算时的值撤销旧贡献。任务清理可能隐藏任务，原版也可能已清掉接受者引用。
    private readonly record struct Entry(QuestScriptDef? Root, int Owner, bool Hidden, bool Won)
    {
        internal static Entry Capture(Quest q)
        {
            if (q.root == null || !q.EverAccepted) return default;
            var state = q.State;
            if (state != QuestState.EndedSuccess && state != QuestState.EndedFailed) return default;
            return new(q.root, q.AccepterPawn?.thingIDNumber ?? -1, q.hidden || q.hiddenInUI,
                state == QuestState.EndedSuccess);
        }
    }

    private readonly Dictionary<(int, bool), Group> groups = new();
    // 仅首次查询后跟踪原版列表，未结算任务用 default 占位，排除列表外的 End 通知。
    private readonly Dictionary<Quest, Entry> entries = new(ReferenceEqualityComparer.Instance);
    private List<Quest>? source;
    private int indexedCount;

    internal void Invalidate()
    {
        source = null;
        entries.Clear();
        groups.Clear();
    }

    // 原版永久丢弃角色时会清空任务接受者。直接释放个人分组，避免再次遍历全部任务。
    internal void ForgetAccepter(int id)
    {
        if (source == null || id < 0) return;
        groups.Remove((id, true));
        groups.Remove((id, false));
    }

    private void Adjust(int owner, bool includeHidden, Entry entry, int delta)
    {
        var key = (owner, includeHidden);
        if (!groups.TryGetValue(key, out var group))
        {
            // 旧贡献可能属于已永久丢弃的接受者，移除任务时仍须扣减全局统计。
            if (delta < 0) return;
            groups[key] = group = new Group();
        }
        group.Adjust(entry.Root!, entry.Won, delta);
        if (group.ByRoot.Count == 0) groups.Remove(key);
    }

    private void Apply(Entry entry, int delta)
    {
        if (entry.Root == null) return;
        Adjust(-1, true, entry, delta);
        if (entry.Owner >= 0) Adjust(entry.Owner, true, entry, delta);
        if (entry.Hidden) return;
        Adjust(-1, false, entry, delta);
        if (entry.Owner >= 0) Adjust(entry.Owner, false, entry, delta);
    }

    internal void Changed(Quest quest)
    {
        if (source == null || quest == null || !entries.TryGetValue(quest, out var old)) return;
        var current = Entry.Capture(quest);
        if (current == old) return;
        Apply(old, -1);
        Apply(current, 1);
        entries[quest] = current;
    }

    internal void Added(List<Quest> list, Quest quest)
    {
        if (source != list || quest == null) return;
        // Add 内的回调可能先查询或结束任务。已建索引时仅同步最终状态。
        if (list.Count == indexedCount) { Changed(quest); return; }
        if (list.Count != indexedCount + 1 || list[^1] != quest || !entries.TryAdd(quest, default))
        {
            Invalidate();
            return;
        }
        indexedCount++;
        Changed(quest);
    }

    internal void Removed(List<Quest> list, Quest quest)
    {
        if (source != list || quest == null || list.Count == indexedCount) return;
        if (list.Count != indexedCount - 1 || !entries.Remove(quest, out var old))
        {
            Invalidate();
            return;
        }
        indexedCount--;
        Apply(old, -1);
    }

    internal Totals Read(List<Quest> quests, int owner, bool includeHidden, QuestScriptDef[] roots)
    {
        if (source != quests || indexedCount != quests.Count)
        {
            Invalidate();
            entries.EnsureCapacity(quests.Count);
            foreach (var q in quests)
            {
                if (q == null) continue;
                var entry = Entry.Capture(q);
                if (entries.TryAdd(q, entry)) Apply(entry, 1);
            }
            source = quests;
            indexedCount = quests.Count;
        }
        if (!groups.TryGetValue((owner, includeHidden), out var g)) return default;
        if (roots.Length == 0) return g.All;
        Totals result = default;
        foreach (var root in roots)
        {
            if (!g.ByRoot.TryGetValue(root, out var n)) continue;
            result.Success += n.Success;
            result.Failure += n.Failure;
            if (n.Success > 0) result.Distinct++;
        }
        return result;
    }
}
