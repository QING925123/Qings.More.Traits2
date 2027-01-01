#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace QING_Traits;

/// <summary>语言相关的只读展示数据。滚动、展开与当前角色均属于窗口实例。</summary>
internal sealed record TraitThoughtFacts(List<TraitThoughtFacts.Group> Groups, string Preview, string Search)
{
    internal sealed record Group(string Key, string Title, string[] Rows, bool Foldable, TraitThoughtConditions.Entry[]? Cards = null);
    internal static TraitThoughtFacts Create(Dictionary<string, List<string>> rows,
        Dictionary<string,List<TraitThoughtConditions.Entry>>? cards = null)
    {
        List<Group> groups = [];
        foreach (var key in new[] { "Combo", "Peers", "Threshold", "Behavior", "Opinion", "Food", "Constant", "Related", "RelatedOpinion", "Reaction", "Exempt", "Good", "Lost", "Mixed" })
        {
            if (cards != null && cards.TryGetValue(key,out var entries))
            {
                string heading = key switch
                {
                    "Reaction" => TraitThoughtConditions.T("React"),
                    "RelatedOpinion" => TraitThoughtConditions.T("Give"),
                    _ => TraitThoughtFormatter.L(key)
                };
                groups.Add(new(key,TraitThoughtFormatter.L("Count",heading,entries.Count.ToString()),
                    entries.Select(x=>string.Join("\n",new[]{x.Heading,x.Hint,x.Detail}.Where(v=>v.Length>0))).ToArray(),
                    true, entries.ToArray()));
                continue;
            }
            if (!rows.TryGetValue(key, out var list) || list.Count == 0) continue;
            bool fold = key is "Related" or "RelatedOpinion" or "Good" or "Lost" or "Mixed" or "Exempt";
            var title = TraitThoughtFormatter.L(key);
            if (fold) title = TraitThoughtFormatter.L("Count", title, list.Count.ToString());
            groups.Add(new(key, title, list.ToArray(), fold));
        }
        if (groups.Count == 0) return new(groups, "", "");
        var summary = "\n\n" + TraitThoughtFormatter.L("Summary", groups.Sum(g => g.Rows.Length).ToString());
        var full = summary;
        foreach (var g in groups)
        {
            var text = "\n" + g.Title + "\n" + string.Join("\n", g.Rows);
            summary += g.Foldable ? "\n" + g.Title : text;
            full += text;
        }
        return new(groups, summary, full);
    }
}
