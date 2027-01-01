#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits;

/// <summary>只保留最终 Def 的反向引用。延迟到第一次查询，此时补丁、继承及交叉引用已经完成。</summary>
internal static class TraitThoughtIndex
{
    internal enum Role { Immune, Incoming, Outgoing, Combo, Peers, Threshold, Special, Reaction, Related }
    internal readonly record struct Rule(ThoughtDef Thought, Role Role, int? Degree = null, string? Key = null);
    // 只保存最终定义之间的边，不持有角色或地图。多个前置情境可能指向同一记忆。
    private static readonly Dictionary<ThoughtDef,List<ThoughtDef>> sources = [];
    internal static IReadOnlyList<ThoughtDef> Sources(ThoughtDef t) =>
        sources.TryGetValue(t,out var list) ? list : Array.Empty<ThoughtDef>();

    private static Dictionary<TraitDef, List<Rule>>? index;
    internal static IReadOnlyList<Rule> For(TraitDef trait)
    {
        index ??= Build();
        return index.TryGetValue(trait, out var items) ? items : Array.Empty<Rule>();
    }

    private static Dictionary<TraitDef, List<Rule>> Build()
    {
        sources.Clear();
        Dictionary<TraitDef, List<Rule>> result = [];
        void Add(TraitDef? t, Rule rule)
        {
            if (t == null) return;
            if (!result.TryGetValue(t, out var list)) result[t] = list = [];
            if (!list.Contains(rule)) list.Add(rule);
        }
        foreach (var thought in DefDatabase<ThoughtDef>.AllDefsListForReading)
        {
            if (thought.stages.NullOrEmpty() || !thought.stages.Exists(s => s != null)) continue;
            if (thought.producesMemoryThought is { } memory && memory != thought)
            {
                if (!sources.TryGetValue(memory,out var links)) sources[memory] = links = [];
                links.Add(thought);
            }
            if (TraitThoughtConditions.Owner(thought.defName) is { } owner &&
                (thought.defName != "QING_WEZY_NotCat" || DefDatabase<ThingDef>.GetNamedSilentFail("Kiiro_Race") != null))
                Add(DefDatabase<TraitDef>.GetNamedSilentFail(owner),new(thought,
                    owner == "QING_JC" ? Role.Related : Role.Reaction));
            foreach (var req in ThoughtUtility.GetNullifyingTraits(thought))
                if (req?.def != null && thought.neverNullifyIfAnyTrait?.Contains(req.def) != true)
                    Add(req.def, new(thought, Role.Immune, req.degree));
            // 原版与其他模组的 requiredTraits 只代表关联条件，不承诺效果已生效。
            // 专属工作器先登记，避免同一规则在观察者栏重复出现。
            if (thought.stages[0] != null) TraitThoughtResolver.Bind(thought, Add);
            if (thought.requiredTraits.NullOrEmpty() || thought.invert) continue;
            foreach (var trait in thought.requiredTraits)
            {
                if (trait == null || result.TryGetValue(trait, out var existing) &&
                    existing.Exists(r => r.Thought == thought && r.Role != Role.Immune)) continue;
                Add(trait, new(thought, Role.Related,
                    thought.RequiresSpecificTraitsDegree ? thought.requiredTraitsDegree : null));
            }
        }
        // 同一特性先解释一般评价，再列相识、执念等专属条件。
        foreach (var items in result.Values)
        {
            var special = items.FindAll(rule => rule.Role == Role.Special);
            if (special.Count == 0) continue;
            items.RemoveAll(rule => rule.Role == Role.Special);
            items.AddRange(special);
        }
        return result;
    }

    // 与面板缓存同时失效，不能让旧语言或旧 Def 留在已构建的说明里。
    private sealed class CacheManagerImpl : QingCacheManagerBase
    {
        public static CacheManagerImpl Instance { get; } = new();
        public override string CacheName => "TraitThoughtIndex";
        public override int ItemCount => index?.Count ?? 0;
        public override CacheScope Scope => CacheScope.DefDerived;
        public override int ClearPriority => 31;
        public override void Initialize() { }
        public override void Clear()
        {
            sources.Clear();
            index = null;
            TraitMechanismExtension.ClearSheets();
        }
        public override void Refresh() => Clear();
    }
}
