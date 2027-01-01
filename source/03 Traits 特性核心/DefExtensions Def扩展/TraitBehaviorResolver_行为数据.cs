#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RimWorld;
using Verse;
using QING_Traits.MentalStates;

namespace QING_Traits;

/// <summary>仅缓存定义和本地化说明。读数在已打开的窗口中取自对应组件，不缓存角色。</summary>
internal sealed record TraitBehavior(string Name, string Text, HediffDef? Source = null,
    HediffCompProperties? Config = null, int Index = -1, bool Supplement = false, string? Guide = null, bool Danger = false)
{
    internal string? Read(Pawn pawn)
    {
        if (Source == null || Config == null ||
            pawn?.health?.hediffSet?.GetFirstHediffOfDef(Source) is not HediffWithComps h ||
            h.comps == null) return null;
        foreach (var c in h.comps)
        {
            if (c.props != Config) continue;
            return c switch
            {
                HediffComp_QING_PeriodicEffect p when p.PanelRemaining(Index) is int t =>
                    TraitBehaviorResolver.Remaining(t),
                HediffComp_DamageTrigger d => TraitBehaviorResolver.DamageReading(d),
                QING_HediffComp_DynamicTrigger dynamicTrigger => TraitBehaviorResolver.Active(dynamicTrigger.IsActive),
                HediffComp_DamageLimiter l when l.PanelCooldown > 0 => TraitBehaviorResolver.LimitReading(l),
                HediffComp_DamageLimiter l when l.PanelCharges >= 0 => TraitBehaviorResolver.Charges(l.PanelCharges),
                HediffComp_Shield when h is Hediff_Shield shield => TraitBehaviorResolver.Energy(shield),
                _ => null
            };
        }
        return null;
    }
}

/// <summary>由程度面板持有。逐组提取展示值，不调用判定、随机或奖励执行器。</summary>
internal sealed partial class TraitBehaviorResolver
{
    private readonly List<TraitBehavior> items = [];
    private int groupStart;

    // 每个条件分支独立归组。同一奖励由不同条件授予时不能跨组去重。
    private void GroupResonance(int start, HediffDef source)
    {
        if (items.Count <= start || items[start].Guide != "Resonance") return;
        for (int i = start + 2; i < items.Count; i++)
            items[i] = items[i] with { Text = Lines(B("While", source.LabelCap.ToString()), items[i].Text) };
    }
    private bool supplement;
    private static string B(string key, params string[] args) =>
        ("QING_Behavior_" + key).Translate(args.Select(x => (NamedArgument)x).ToArray()).ToString();
    private static string Num(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Percent(float value) => Num(value * 100d) + "%";
    private static string Time(int t) => t >= 60000 ? B("Days", Num(t/60000d)) :
        t >= 1250 && t % 125 == 0 ? B("Hours", Num(t/2500d)) :
        B("Seconds", Num(t/60d));
    internal static string Active(bool active) => B(active ? "Active" : "Inactive");
    internal static string? DamageReading(HediffComp_DamageTrigger d)
    {
        string result = Join([d.PanelRemaining >= 0 ? B("UsesLeft", Num(d.PanelRemaining)) : null,
            d.PanelCooldown > 0 && d.PanelRemaining != 0 ? Remaining(d.PanelCooldown) : null]);
        return result.Length == 0 ? null : result;
    }
    internal static string LimitReading(HediffComp_DamageLimiter l) =>
        Join([l.PanelCharges >= 0 ? Charges(l.PanelCharges) : null, Remaining(l.PanelCooldown)]);
    internal static string Remaining(int t) => B("Remain", Time(Math.Max(0,t)));
    internal static string Charges(int t) => B("Charges",Num(t));
    internal static string Energy(Hediff_Shield shield) =>
        Join([B("Energy",Num(shield.Energy) + " / " + Num(shield.EnergyMax)),
            !shield.ShieldEnabled ? B("Off") : null,
            shield.IsShieldInCooldown ? Remaining(shield.ShieldBrokenTick + shield.Props.BrokenCooldownTicks - GenTicks.TicksGame) : null]);
    private static string Join(IEnumerable<string?> parts, string sep = " · ") =>
        string.Join(sep,parts.Where(x => !string.IsNullOrWhiteSpace(x)));
    private static string Lines(params string?[] parts) => Join(parts,"\n");
    private static string? Cool(int t) => t > 0 ? B("Cool", Time(t)) : null;
    private static string? Label<T>(string? name) where T : Def =>
        name.NullOrEmpty() ? null : DefDatabase<T>.GetNamedSilentFail(name)?.label;
    private void Immunity(IEnumerable<HediffDef> defs, HediffDef? source = null, int stage = 0)
    {
        var labels = defs.Where(x => x != null).Select(x => x.label.NullOrEmpty() ? x.defName : x.label)
            .Where(x => !x.NullOrEmpty()).Distinct().ToList();
        if (labels.Count == 0) return;
        var condition = source == null ? null : B("While", source.LabelCap.ToString());
        Add(B("ImmuneList", Num(labels.Count)), Lines(condition,
            stage > 0 ? B("StageNumber", Num(stage)) : null,
            Join(labels, "QING_Mech_List".Translate().ToString())), guide: "Immunity");
    }

    private void Add(string name, string? text, HediffDef? source = null, HediffCompProperties? config = null, int index = -1, string? guide = null, bool danger = false)
    {
        if (!string.IsNullOrWhiteSpace(text) && !items.Skip(groupStart).Any(i => i.Name == name && i.Text == text &&
            (source == null || i.Config == config && i.Index == index)))
            items.Add(new(name,text,source,config,index,supplement,guide,danger));
    }

    internal static List<TraitBehavior> Build(TraitDef def, TraitDegreeData data, TraitMechanismExtension? ext,
        ref string? intro, ref string? body)
    {
        if (ext?.hideBehaviors == true) return [];
        var r = new TraitBehaviorResolver();
        // 直接免疫来自特性本身，无需手动勾选 showImmunity。可选 DLC 未加载时跳过空引用。
        if (def.GetModExtension<TraitHediffImmunityExtension>()?.immuneHediffs is { Count: > 0 } immune)
            r.Immunity(immune);
        r.Vanilla(def, data, ref intro);
        if (ext?.replaceStatus != true)
        {
            r.supplement = !intro.NullOrEmpty() || !body.NullOrEmpty();
            r.Events(def);
            var apps = def.GetModExtension<TraitHediffExtension>()?.hediffApplications;
            if (apps != null)
                foreach (var app in apps)
                {
                    if (app?.hediffDef is not { } source) continue;
                    int start = r.groupStart = r.items.Count;
                    r.Conditions(app);
                    if (source.stages != null)
                        for (int i = 0; i < source.stages.Count; i++)
                            if (source.stages[i]?.makeImmuneTo is { Count: > 0 } list)
                                r.Immunity(list, source, source.stages.Count > 1 ? i + 1 : 0);
                    foreach (var c in source.comps ?? [])
                    {
                        if (c == null) continue;
                        r.Trigger(source,c);
                        r.Special(source,c);
                    }
                    if (app.requiredColonyTraits is { Count: > 0 } || app.requiredHediffs is { Count: > 0 })
                        r.GroupResonance(start, source);
                }
        }
        if (intro.NullOrEmpty() && body.NullOrEmpty())
            for (int i=0; i<r.items.Count; i++) r.items[i] = r.items[i] with { Supplement = false };
        r.supplement = false;
        r.Providers(def, ref intro, ref body);
        // 没有独立词条时仍显示直接授予的状态名，不从疾病描述推断实际效果。
        if (r.items.Count == 0 && intro.NullOrEmpty() && body.NullOrEmpty() && ext?.replaceStatus != true &&
            ext?.showStage != true && def.GetModExtension<TraitHediffExtension>()?.hediffApplications is { } grants)
            foreach (var grant in grants)
                if (grant is { applyImmediately: true, affectSelf: true, IsRadiusEffect: false, activateOnKill: false } &&
                    grant.hediffDef is { } status && status is not QING_BondDef)
                    r.Add(B("Attached"), Lines(status.label, StageEffects(status)));
        // 放在状态兜底之后，避免遮掉直接授予的状态。仅在 Shift 详情和检索中显示。
        if (TraitCopyPolicy.IsUnique(def))
            r.items.Add(new("QING_Unique_Tip".Translate().ToString(), "QING_Unique_Detail".Translate().ToString(),
                Supplement: true, Guide: "Unique"));
        return r.items;
    }
}
