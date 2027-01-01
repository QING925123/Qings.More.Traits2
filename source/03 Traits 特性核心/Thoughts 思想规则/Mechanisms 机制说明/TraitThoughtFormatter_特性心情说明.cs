#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RimWorld;
using Verse;
using static QING_Traits.TraitThoughtIndex;
using QING_Traits.TraitRaritySystem;

namespace QING_Traits;

/// <summary>展示规则的基础值，不调用工作器模拟某个角色此刻的心情。</summary>
internal static class TraitThoughtFormatter
{
    internal static string L(string key, params string[] args) =>
        ("QING_Mech_Mood" + key).Translate(args.Select(x => (NamedArgument)x).ToArray()).ToString();

    private static string Names(IEnumerable<TraitDef> traits, string join = "Or", int? degree = null) =>
        string.Join(L(join), traits.Where(t => t != null).Distinct().Select(t =>
        {
            var data = t.degreeDatas?.FirstOrDefault(d => d.degree == degree) ?? t.degreeDatas?.FirstOrDefault();
            if (degree == null && t.degreeDatas is { Count: > 1 })
                return string.Join(" / ", t.degreeDatas.Where(d => !d.label.NullOrEmpty()).Select(d => d.label.StripTags()).Distinct());
            var label = (data?.label ?? t.label ?? L("Unnamed")).StripTags();
            if (data == null || !TraitColorLoader.HasPanelRarity(t,data.degree)) return label;
            var rarity = TraitRarityDefCache.GetRarityDef(TraitColorLoader.GetTraitRarityType(t,data.degree));
            return rarity == null ? label : label.Colorize(rarity.GetColor());
        }));

    internal static string Value(float number) => number.ToString("+0.##;-0.##;0")
        .Colorize(number < 0 ? new UnityEngine.Color(1f,.57f,.54f) : new UnityEngine.Color(.52f,.89f,.65f));

    // 原版部分名称要求角色、派系或物品参数。预览没有这些实例，不把占位符暴露给玩家。
    internal static string Title(ThoughtDef t)
    {
        var labels = t.stages.Where(x => x != null).Select(x => x.label ?? x.labelSocial)
            .Where(x => !x.NullOrEmpty()).Distinct().ToArray();
        if (labels.Length == 0) labels = [t.label.NullOrEmpty() ? L("Unnamed") : t.label];
        string title = labels.Length == 1 ? labels[0] : labels[0] + " … " + labels[^1];
        if (t.defName.EndsWith("Died", StringComparison.Ordinal) || t.defName.EndsWith("Lost", StringComparison.Ordinal) ||
            t.defName == "BondedAnimalReleased") title = title.Replace("{0}", "").Replace("  ", " ").Trim();
        return Regex.Replace(title, @"\{[^{}]*\}|\[[A-Z_]+\]", "…");
    }

    internal static TraitThoughtFacts Format(TraitDef trait, int degree, TraitMechanismExtension? ext)
    {
        Dictionary<string,List<string>> rows = [];
        void Row(string key, string text)
        {
            if (!rows.TryGetValue(key, out var list)) rows[key] = list = [];
            // 同名的文化变体共用显示行。索引仍保留所有原始定义，按角色方向和免疫例外分开。
            if (key is "Good" or "Lost" or "Mixed" or "Exempt" && list.Contains(text)) return;
            list.Add(text);
        }
        Dictionary<string,List<TraitThoughtConditions.Entry>> cards = [];
        void Card(string key, TraitThoughtConditions.Entry? item)
        {
            if (item == null) return;
            if (!cards.TryGetValue(key,out var list)) cards[key] = list = [];
            list.Add(item);
        }
        var current = trait.degreeDatas?.FirstOrDefault(d => d?.degree == degree);
        if (current != null && ext?.hideBehaviors != true)
        {
            // 原版由互动接收者检查斗殴概率，不扩写为双向免疫。
            if (current.socialFightChanceFactor != 1f && ext?.hideSocialOpinions != true)
                Row("Behavior","QING_Behavior_Fight".Translate(current.socialFightChanceFactor.ToString("0.##")).ToString());
            foreach (var line in TraitBehaviorResolver.Ingestion(current)) Row("Food",line);
        }
        List<(int Rank,string Line)> scars = [];
        HashSet<(ThoughtDef,Role)> seen = [];
        foreach (var rule in For(trait))
        {
            var t = rule.Thought;
            if (rule.Degree is int required && required != degree || ext?.excludedThoughts?.Contains(t) == true ||
                !seen.Add((t,rule.Role))) continue;
            var stage = t.stages[0];
            var social = t.GetModExtension<ThoughtExtension_ObservedTraits>();
            string Factor(string text) => t.effectMultiplyingStat == null ? text :
                text + "\n" + L("Factor", t.effectMultiplyingStat.label);
            string Opinion() => Value((stage ?? t.stages.First(s => s != null)).baseOpinionOffset);
            switch (rule.Role)
            {
                case Role.Related:
                {
                    // 多档按实际标签和数值逐档配对，不从工作器名称推断事件、持续时间或触发概率。
                    if (t.neverNullifyIfAnyTrait.NullOrEmpty() &&
                        (t.nullifyingTraits?.Contains(trait) == true ||
                         t.nullifyingTraitDegrees?.Any(x => x?.def == trait && (x.degree == null || x.degree == degree)) == true))
                        break;
                    bool constant = t.workerClass == typeof(ThoughtWorker_AlwaysActive) && t.stages.Count == 1 &&
                        t.requiredGenes.NullOrEmpty() && t.nullifyingTraits.NullOrEmpty() && t.nullifyingTraitDegrees.NullOrEmpty();
                    if (constant && stage.baseMoodEffect != 0)
                        Row("Constant",Factor(Title(t) + "  " + Value(stage.baseMoodEffect)));
                    else if (!constant && TraitThoughtConditions.Scar(trait,t,out int rank,out string line)) scars.Add((rank,line));
                    else if (!constant) Card("Related",TraitThoughtConditions.Describe(t,false));
                    if (ext?.hideSocialOpinions != true)
                        Card("RelatedOpinion",TraitThoughtConditions.Describe(t,true));
                    break;
                }
                case Role.Reaction when ext?.hideSocialOpinions != true:
                    Card("Reaction",TraitThoughtConditions.Describe(t,true));
                    break;
                case Role.Immune when ext?.hideThoughtImmunities != true:
                {
                    bool positive = t.stages.Any(s => s?.baseMoodEffect > 0);
                    bool negative = t.stages.Any(s => s?.baseMoodEffect < 0);
                    bool opinion = !positive && !negative && t.stages.Any(s => s != null && s.baseOpinionOffset != 0);
                    string title = Title(t);
                    if (opinion && social?.traits is { Count: > 0 } && !social.invert && !t.invert)
                        title = L("Avoid", Names(social.traits), Opinion());
                    if (!t.neverNullifyIfAnyTrait.NullOrEmpty()) title += "\n" + L("Unless", Names(t.neverNullifyIfAnyTrait));
                    Row(opinion ? "Exempt" : positive == negative ? "Mixed" : positive ? "Lost" : "Good", title);
                    break;
                }
                case Role.Combo when ext?.hideCombinedMoods != true:
                {
                    var combo = t.GetModExtension<ThoughtExtension_CombinedTraits>();
                    string others = Names(combo.allOf.Where(x => x != trait), "And");
                    Row("Combo", Title(t) + "\n" + Factor(L(combo.invert ^ t.invert ? "Missing" : "With", others, Value(stage.baseMoodEffect))));
                    break;
                }
                case Role.Peers when ext?.hidePeerMoods != true:
                {
                    var peers = t.GetModExtension<ThoughtExtension_TraitPeers>();
                    string text = L("PeerCount", Names([trait]), L(peers.countSelf ? "Self" : "Others"));
                    var limits = peers.stageThresholds.NullOrEmpty() ? new List<int>{1} : peers.stageThresholds;
                    for (int i = 0; i < Math.Min(limits.Count,t.stages.Count); i++)
                        text += "\n" + L("Tier",limits[i].ToString(),Value(t.stages[i].baseMoodEffect));
                    Row("Peers",Factor(text));
                    break;
                }
                case Role.Threshold when ext?.hideRelationshipMoods != true:
                {
                    var a = t.GetModExtension<ThoughtExtension_OpinionThreshold>();
                    Row("Threshold", Title(t) + "\n" + Factor(L("Limit", (a.hostile ? "≤ " : "≥ ") + a.threshold, Value(stage.baseMoodEffect))));
                    break;
                }
                case Role.Special when ext?.hideSocialOpinions != true:
                    Row("Opinion", Factor(L(rule.Key!, Opinion())));
                    break;
                case Role.Incoming or Role.Outgoing when ext?.hideSocialOpinions != true:
                {
                    bool inverse = social.invert ^ t.invert;
                    string text;
                    // 双方条件相同且无额外门槛时，两次索引可以共用一行双向说明。
                    if (!inverse && !t.requiredTraits.NullOrEmpty() && !t.RequiresSpecificTraitsDegree &&
                        t.nullifyingTraits.NullOrEmpty() && t.nullifyingTraitDegrees.NullOrEmpty() &&
                        social.traits.ToHashSet().SetEquals(t.requiredTraits))
                    {
                        if (rule.Role == Role.Incoming) Row("Opinion",Factor(L("Mutual",Names(social.traits),Opinion())));
                        break;
                    }
                    if (rule.Role == Role.Outgoing)
                        text = L(inverse ? "Without" : "To", Names(social.traits), Opinion());
                    else if (inverse) text = L("Negated",Title(t),Opinion());
                    else if (t.requiredTraits.NullOrEmpty()) text = L("Incoming",Opinion());
                    else text = L("From", Names(t.requiredTraits,degree:t.RequiresSpecificTraitsDegree ? t.requiredTraitsDegree : null),Opinion());
                    if (rule.Role == Role.Incoming && !t.nullifyingTraits.NullOrEmpty())
                        text += "\n" + L("Except",Names(t.nullifyingTraits));
                    Row("Opinion", Factor(text));
                    break;
                }
            }
        }
        if (scars.Count != 0)
            Card("Related",new(TraitThoughtConditions.T("Counted",TraitThoughtConditions.T("Scars"),scars.Count.ToString()),
                "",string.Join("\n",scars.OrderBy(x=>x.Rank).Select(x=>x.Line)),"Hediff",scars.Count));
        return TraitThoughtFacts.Create(rows,cards);
    }
}
