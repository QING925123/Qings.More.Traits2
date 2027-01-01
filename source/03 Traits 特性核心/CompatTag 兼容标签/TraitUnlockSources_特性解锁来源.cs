#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Verse;

namespace QING_Traits;

/// <summary>借用原版补丁生命周期读取最终 XML。只观察条件，不向 Def 写入扩展。</summary>
public sealed class PatchOperation_TraitUnlockSources : PatchOperation
{
    private XmlDocument? document;

    protected override bool ApplyWorker(XmlDocument xml)
    {
        document = xml;
        return true;
    }

    public override void Complete(string modIdentifier)
    {
        // 后加载的模组仍可能改条件。等全部补丁结束再读取，并立即释放统一文档引用。
        var root = document?.DocumentElement;
        document = null;
        base.Complete(modIdentifier);
        if (root != null) TraitUnlockSources.Read(root);
    }
}

/// <summary>仅保留本模组特性的根节点依赖。子元素条件只控制局部效果。</summary>
internal static class TraitUnlockSources
{
    private static readonly Dictionary<string, (string All, string Any)> requirements = new(StringComparer.Ordinal);
    internal static event Action? Reloaded;

    internal static void Read(XmlElement root)
    {
        requirements.Clear();
        foreach (XmlNode node in root.ChildNodes)
        {
            if (node is not XmlElement { Name: "TraitDef" or "RimWorld.TraitDef" } trait) continue;
            string all = trait.GetAttribute("MayRequire");
            string any = trait.GetAttribute("MayRequireAnyOf");
            if (all.Length == 0 && any.Length == 0) continue;
            if (trait["defName"]?.InnerText.Trim() is not { } name || !name.StartsWith("QING_", StringComparison.Ordinal)) continue;
            requirements[name] = (all, any);
        }

        // 首次启动由注入器在翻译完成后初始化。开发模式重载时等原版回填 Def 再重建。
        if (Reloaded is { } rebuild) LongEventHandler.ExecuteWhenFinished(rebuild);
    }

    internal static string? Resolve(string defName, CompatTagExtension? manual)
    {
        if (!string.IsNullOrWhiteSpace(manual?.tagGroup))
            return Colored(("QING_CompatTag_" + manual.tagGroup.Trim()).Translate().ToString(),
                string.IsNullOrWhiteSpace(manual.colorHex) ? "FFFFFF" : manual.colorHex);

        if (!requirements.TryGetValue(defName, out var gates)) return null;
        var required = Ids(gates.All);
        List<string> parts = [];
        foreach (string id in required)
        {
            if (ActiveLabel(id) is not { } label) return null;
            parts.Add(label);
        }

        var alternatives = Ids(gates.Any);
        // 必选项已经满足任选条件时，无需再列出同一个来源。
        if (alternatives.Length > 0 && !alternatives.Intersect(required, StringComparer.OrdinalIgnoreCase).Any())
        {
            var active = alternatives.Select(ActiveLabel).OfType<string>().ToArray();
            if (active.Length == 0) return null;
            string options = string.Join($" {"QING_CompatTag_Or".Translate()} ", active);
            parts.Add(active.Length == 1 ? options : $"{"QING_CompatTag_Any".Translate()} ({options})");
        }
        return parts.Count == 0 ? null : string.Join(" + ", parts);
    }

    private static string[] Ids(string value) => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static string Colored(string name, string hex) => $"<color=#{hex}>{name}</color>";

    private static string? ActiveLabel(string id)
    {
        // 与原版 AllModsActiveNoSuffix / AnyModActiveNoSuffix 保持一致，兼容本地与工坊副本。
        var mod = ModLister.GetActiveModWithIdentifier(id, ignorePostfix: true);
        if (mod == null) return null;
        string key = id.ToLowerInvariant();
        (string group, string color) = key switch
        {
            ModContentPack.AnomalyModPackageId => ("Anomaly", "CC2233"),
            ModContentPack.RoyaltyModPackageId => ("Royalty", "D4AF37"),
            ModContentPack.BiotechModPackageId => ("Biotech", "2A7FFF"),
            ModContentPack.IdeologyModPackageId => ("Ideology", "8B3A8B"),
            ModContentPack.OdysseyModPackageId => ("Odyssey", "6CB4EE"),
            _ => ("", "")
        };
        if (group.Length != 0) return Colored(("QING_CompatTag_" + group).Translate().ToString(), color);

        // 不用随进程变化的字符串哈希，也不消耗游戏随机数。避免模组名被当成富文本或占位符。
        uint hash = 0;
        foreach (char ch in key) hash = unchecked(hash * 31 + ch);
        ReadOnlySpan<string> palette = ["86D7FF", "A8E6A1", "F7C58B", "C5ACFF", "FFAEC9", "82E4D8"];
        string name = string.IsNullOrWhiteSpace(mod.Name) ? id : mod.Name;
        return Colored(name.Replace('<', '＜').Replace('>', '＞').Replace('{', '｛').Replace('}', '｝'),
            palette[(int)(hash % (uint)palette.Length)]);
    }
}
