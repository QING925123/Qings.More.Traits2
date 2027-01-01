#nullable enable
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>手册与描述共用同一份本地化标签。开关只控制描述尾标，不改变解锁资格。</summary>
[StaticConstructorOnStartup]
internal static class TraitCompatTagInjector
{
    private static readonly Dictionary<TraitDef, string> tags = [];
    internal static int Revision { get; private set; }

    static TraitCompatTagInjector()
    {
        TraitUnlockSources.Reloaded += Rebuild;
        LongEventHandler.ExecuteWhenFinished(Rebuild);
    }

    internal static string? TagFor(TraitDef def) => tags.GetValueOrDefault(def);

    private static void Rebuild()
    {
        Apply(false);
        tags.Clear();
        foreach (TraitDef def in DefDatabase<TraitDef>.AllDefs)
        {
            if (def?.degreeDatas == null) continue;
            var source = TraitUnlockSources.Resolve(def.defName, def.GetModExtension<CompatTagExtension>());
            if (source != null)
                tags[def] = $"<color=#FFFF00>{"QING_CompatTag_Prefix".Translate()}</color>{source}";
        }
        Apply(Qing_Mod.Settings?.ShowTraitCompatTags ?? true);
    }

    /// <summary>只增删本模组已生成的尾标，保留其他模组在启动后对正文的修改。</summary>
    public static void Apply(bool show)
    {
        foreach (var (def, tag) in tags)
        {
            if (def.degreeDatas == null) continue;
            string suffix = "\n\n\n" + tag;
            foreach (var data in def.degreeDatas)
            {
                if (data == null) continue;
                string text = data.description ?? string.Empty;
                if (show)
                {
                    if (!text.Contains(suffix, System.StringComparison.Ordinal)) data.description = text + suffix;
                }
                else if (text.Contains(suffix, System.StringComparison.Ordinal))
                    data.description = text.Replace(suffix, string.Empty);
            }
        }
        Revision++;
    }
}
