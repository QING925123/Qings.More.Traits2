using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>可选的机制补充。通用技能、计数器和羁绊读取玩法绑定，扩展只补充语义、命令及链接。</summary>
public sealed class TraitMechanismExtension : DefModExtension
{
    public int degree = 0;
    public string description;
    public string statusDescription;
    public string skillDescription;
    public List<PanelEntry> skills = [];
    public List<PanelEntry> sections = [];
    public List<PanelLink> keywords = [];
    public bool replaceStatus;
    public bool replaceSkills;
    public bool hideProgress;
    public bool hideBehaviors;
    public bool showImmunity;
    public bool showBreaks;
    public bool showStage;
    // 仅影响说明；局部手写例外优先按 ThoughtDef 排除。
    public bool hideThoughtImmunities, hideSocialOpinions, hideCombinedMoods, hidePeerMoods, hideRelationshipMoods;
    public List<ThoughtDef> excludedThoughts = [];

    public sealed class PanelEntry
    {
        public string label;
        public string description;
    }

    public sealed class PanelLink
    {
        public string label;
        public string page;
        public string heading;
    }

    // 兼容首批试点的 Keyed 配置。新条目直接填写正文。
    public string textKey;
    public string commandKey;
    public string actionTextKey;
    public string manualPage;
    public string headingKey;
    public string keywordKey;

    internal sealed record Meter(HediffDef Source, HediffCompProperties_QING_EventCounter Config, string Label)
    {
        // 静态上限来自 Def，实例进度只在浮窗绘制时读取。未初始化时不伪造零进度。
        internal int? Completed(Pawn pawn)
        {
            var status = pawn?.health?.hediffSet?.GetFirstHediffOfDef(Source) as HediffWithComps;
            if (status?.comps != null)
                foreach (var comp in status.comps)
                    if (comp is HediffComp_QING_EventCounter counter && counter.Props == Config)
                        return System.Math.Clamp(Config.maxCount - counter.RemainingForDisplay, 0, Config.maxCount);
            return null;
        }
    }

    internal sealed record Skill(string Name, string Detail);
    internal sealed record Sheet(string Text, List<Meter> Meters, List<Skill> Skills,
        List<PanelLink> Links, string BondTitle, string Preview, string Search, string Intro, List<Skill> Sections, bool HideProgress, TraitThoughtFacts Thoughts, bool HasMechanics, List<TraitBehavior> Behaviors)
    {
        // 空态只由 Shift 窗口绘制，预览与搜索继续使用空串。
        internal bool IsEmpty => !HasMechanics && Thoughts.Groups.Count == 0;
        internal bool HasState => !Text.NullOrEmpty() || Meters.Count > 0 || !BondTitle.NullOrEmpty();
    }

    // 每个程度只解析一次，包括没有适用机制的情况。切换语言后重建。
    private sealed class Entry
    {
        internal object Language;
        internal Sheet Value;
    }
    private static readonly ConditionalWeakTable<TraitDegreeData, Entry> Cache = new();

    internal static void ClearSheets() => Cache.Clear();

    internal static Sheet For(TraitDef def, TraitDegreeData data)
    {
        if (data == null || def == null) return null;
        var entry = Cache.GetOrCreateValue(data);
        if (entry.Value == null || entry.Language != LanguageDatabase.activeLanguage)
        {
            entry.Language = LanguageDatabase.activeLanguage;
            var ext = def.modExtensions?.OfType<TraitMechanismExtension>().FirstOrDefault(x => x.degree == data.degree);
            // 特性来源、命名前缀和正文颜色均不决定能否展开。左栏保留原始提示。
            entry.Value = Build(def, data, ext);
        }
        return entry.Value;
    }

    internal static string Preview(TraitDef def, TraitDegreeData data) => For(def, data)?.Preview ?? "";

    internal static string SearchText(TraitDef def, TraitDegreeData data)
    {
        return For(def, data)?.Search ?? "";
    }

    private static string Local(string key) => !key.NullOrEmpty() && key.CanTranslate() ? key.Translate().ToString() : null;

    private static Sheet Build(TraitDef def, TraitDegreeData data, TraitMechanismExtension ext)
    {
        List<Meter> meters = [];
        List<Skill> skills = [];
        QING_BondDef bond = null;
        // 羁绊在 ResolveReferences 时已挂到成员的健康状态扩展，无需再次遍历数据库。
        var apps = def.GetModExtension<TraitHediffExtension>()?.hediffApplications;
        if (ext?.replaceStatus != true && apps != null)
            foreach (var app in apps)
            {
                if (app?.hediffDef is not { } source) continue;
                if (source is QING_BondDef group) bond = group;
                if (source.comps == null) continue;
                foreach (var prop in source.comps)
                    if (prop is HediffCompProperties_QING_EventCounter counter && counter.maxCount > 0)
                        meters.Add(new Meter(source, counter, Local("QING_Mech_" + counter.counterType) ?? source.label));
            }

        var abilities = def.GetModExtension<TraitAbilityExtension>()?.abilities;
        string supplement = ext?.skillDescription ?? Local(ext?.actionTextKey);
        if (ext?.replaceSkills != true && abilities != null)
            foreach (var ability in abilities)
                if (ability != null)
                    skills.Add(new Skill(ability.label, abilities.Count == 1 && supplement != null ? supplement : TraitBehaviorResolver.SkillText(ability)));
        if (Local(ext?.commandKey) is string command) skills.Add(new Skill(command, supplement));
        if (ext?.skills != null)
            foreach (var entry in ext.skills)
                if (!entry.label.NullOrEmpty()) skills.Add(new Skill(entry.label, entry.description));
        if (supplement != null && ((skills.Count == 0 && def.GetModExtension<TraitAbilityExtension>() == null) || abilities?.Count > 1))
            skills.Add(new Skill(Local("QING_Mech_Action"), supplement));

        List<Skill> sections = [];
        if (ext?.sections != null)
            foreach (var entry in ext.sections)
                if (!entry.description.NullOrEmpty()) sections.Add(new Skill(entry.label, entry.description));

        string body = ext?.statusDescription ?? Local(ext?.textKey);
        string intro = ext?.description;
        var behaviors = TraitBehaviorResolver.Build(def, data, ext, ref intro, ref body);
        TraitMechanismFacts.Compose(def, data, ext, ref intro, ref body);
        // 仅处理羁绊档位，不解析作者写的其余花括号。
        if (bond?.levels?.Count >= 3 && body != null)
            body = body.Replace("{0}", bond.levels[1].minTraitCount.ToString())
                       .Replace("{1}", bond.levels[2].minTraitCount.ToString());
        if (bond?.levels is { Count: > 1 } && ext?.statusDescription?.Contains("{0}") != true)
        {
            var thresholds = string.Join(" / ", bond.levels.Select(level => level.minTraitCount));
            var tiers = (bond.singleTraitDefName.NullOrEmpty() ? "QING_Mech_Distinct" : "QING_Mech_Holders")
                .Translate(thresholds).ToString();
            body = body.NullOrEmpty() ? tiers : tiers + "\n" + body;
        }
        string kind = meters.Count > 0 ? "Quest" : bond != null ? "Bond" : null;
        string keyword = Local(ext?.keywordKey) ?? (kind == null ? null : Local("QING_Mech_" + kind));
        string heading = Local(ext?.headingKey) ?? (ext?.keywordKey == null && kind != null ? Local("QING_Mech_" + kind + "Heading") : null);
        string page = ext?.manualPage ?? (kind == null ? null : "ch3_common");

        List<PanelLink> links = [];
        if (keyword != null) links.Add(new PanelLink { label = keyword, page = page, heading = heading });
        if (ext?.keywords != null)
            foreach (var item in ext.keywords)
                if (!item.label.NullOrEmpty() && !behaviors.Any(b => b.Guide != null &&
                    item.page == "ch3_common" && item.heading == Local("QING_Mech_Guide" + b.Guide)))
                    links.Add(item);
        var thoughts = TraitThoughtFormatter.Format(def, data.degree, ext);
        bool mechanics = !(body.NullOrEmpty() && bond == null && meters.Count == 0 && skills.Count == 0 &&
            behaviors.Count == 0 && sections.Count == 0 && intro.NullOrEmpty() && links.Count == 0);

        var preview = new StringBuilder();
        if (!intro.NullOrEmpty()) preview.Append("\n\n").Append(intro);
        foreach (var link in links) preview.Append("\n「").Append(link.label).Append('」');
        if (body != null || meters.Count > 0 || bond != null)
        {
            preview.Append("\n\n【").Append(Local("QING_Mech_Passive")).Append('】');
            if (bond != null) preview.Append(' ').Append(bond.label);
            foreach (var meter in meters) preview.Append("\n - ").Append(meter.Label).Append(" × ").Append(meter.Config.maxCount);
            if (body != null) preview.Append('\n').Append(body);
        }
        // 通用短提示保留原摘要，补充参数只进入 Shift 展开项和全文检索。
        foreach (var item in behaviors)
            if (!item.Supplement)
                preview.Append("\n\n【").Append(item.Name).Append("】\n").Append(item.Text);
        if (skills.Count > 0) preview.Append("\n\n【").Append(Local("QING_Mech_Action")).Append('】');
        foreach (var skill in skills) preview.Append("\n - ").Append(skill.Name).Append("  ").Append(skill.Detail);
        foreach (var section in sections) preview.Append("\n\n").Append(section.Name).Append('\n').Append(section.Detail);
        string summary = preview.ToString() + thoughts.Preview;
        foreach (var item in behaviors)
            if (item.Supplement)
                preview.Append("\n\n【").Append(item.Name).Append("】\n").Append(item.Text);
        return new Sheet(body, meters, skills, links, bond?.label, summary, preview.ToString() + thoughts.Search, intro, sections, ext?.hideProgress == true, thoughts, mechanics, behaviors);
    }
}
