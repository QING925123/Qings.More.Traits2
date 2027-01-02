#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.TraitPool;
using QING_Traits.TraitRaritySystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

public partial class Qing_Mod
{
    private enum BatchField { Chance, Level, Price, Color, Tags }
    private sealed record BatchEdit(string Title, Func<bool> Undo);
    private readonly Stack<BatchEdit> batchHistory = new();

    private void DrawBatchUndo(Rect rect)
    {
        if (!batchHistory.TryPeek(out var last)) return;
        TooltipHandler.TipRegion(rect, last.Title);
        if (QingUIControls.Button(rect, "QING_Batch_Undo".Translate()) && last.Undo())
            batchHistory.Pop();
    }

    private void DrawBatchButton(Rect paste, float gap, BatchField field)
    {
        Rect rect = new(paste.xMax + gap, paste.y, paste.width, paste.height);
        TooltipHandler.TipRegion(rect, "QING_Batch_Tip".Translate());
        // 独立点击区域，不加入普通粘贴的拖动处理。
        using (QingUI.WithColor(QingTheme.AccentAmber)) Widgets.DrawBox(rect, 1);
        if (!Widgets.ButtonImage(rect.ContractedBy(1f), TexButton.Paste, QingTheme.Warning, QingTheme.AccentAmber)) return;
        string input = GUIUtility.systemCopyBuffer ?? string.Empty;
        if (field == BatchField.Tags) PreviewTagBatch(input);
        else PreviewTraitBatch(field, input);
    }

    private static void RejectBatch(string key = "QING_Settings_Msg_PasteInvalid") =>
        Messages.Message(key.Translate(), MessageTypeDefOf.RejectInput, false);

    private void ConfirmBatch(string title, int total, int count, string detail, Func<bool> apply, Func<bool> undo)
    {
        if (count == 0) { RejectBatch("QING_Batch_Same"); return; }
        string prompt = "QING_Batch_Confirm".Translate(title, total, count).ToString() + detail;
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(prompt, () =>
        {
            if (apply()) batchHistory.Push(new BatchEdit(title, undo));
        }, destructive: true));
    }

    // null 代表继承默认值。显式 0、未设置等级和缺省记录必须分开恢复。
    private readonly record struct Overrides(float? Chance, float? Price, Color? Tint, RarityType? Level);
    private readonly record struct RowEdit(TraitRowData Row, Overrides Before, Overrides After);

    private static T? ReadOverride<T>(Dictionary<string, T> map, string key) where T : struct =>
        map.TryGetValue(key, out var value) ? value : null;

    private static void SetOverride<T>(Dictionary<string, T> map, string key, T? value) where T : struct
    {
        if (value.HasValue) map[key] = value.Value;
        else map.Remove(key);
    }

    private static Overrides Snapshot(string key) => new(
        ReadOverride(Settings.TraitCommonalities, key), ReadOverride(Settings.TraitMarketValues, key),
        ReadOverride(Settings.CustomTraitColors, key), ReadOverride(Settings.CustomTraitRarities, key));

    private void PreviewTraitBatch(BatchField field, string input)
    {
        float number = 0;
        Color tint = default;
        RarityType level = RarityType.Unset;
        string title;
        string detail = "";
        switch (field)
        {
            case BatchField.Chance:
            case BatchField.Price:
                if (!float.TryParse(input, out number) || !float.IsFinite(number) ||
                    (field == BatchField.Chance && number < 0)) { RejectBatch(); return; }
                title = field == BatchField.Chance
                    ? $"{"QING_Settings_EditMode_Chance".Translate()}  {(double)number * 100:G7}%"
                    : $"{"QING_Settings_EditMode_Price".Translate()}  {number}";
                break;
            case BatchField.Color:
                if (!TryPasteColor(input, out tint)) { RejectBatch(); return; }
                title = $"{"QING_Settings_EditMode_Color".Translate()}  #{ColorUtility.ToHtmlStringRGB(tint)}";
                break;
            case BatchField.Level:
                var rarity = TraitRarityDefCache.GetAllRarityDefs().FirstOrDefault(r => r.label == input);
                if (rarity == null && input != "QING_Settings_NotSet".Translate().ToString())
                { RejectBatch(); return; }
                level = rarity?.rarityType ?? RarityType.Unset;
                title = $"{"QING_Settings_EditMode_Level".Translate()}  {input}";
                detail = "\n\n" + "QING_Batch_Linked".Translate().ToString();
                break;
            default: return;
        }

        // 固定筛选结果与剪贴板值。确认后即便排序或启用状态改变，也不会跳行。
        List<RowEdit> edits = [];
        HashSet<string> keys = [];
        foreach (int index in filteredRowIndices)
        {
            var row = allRows[index];
            if (TraitAvailability.IsInternal(row.Def) || !keys.Add(row.Key)) continue;
            var old = Snapshot(row.Key);
            Overrides next;
            switch (field)
            {
                case BatchField.Chance:
                    float current = Settings.GetCommonalityForKey(row.Def, row.Data, row.Key);
                    if ((current > 0) == (number > 0) && Math.Abs(current - number) < 0.001f) continue;
                    next = old with { Chance = number };
                    break;
                case BatchField.Price:
                    if (Math.Abs(GetDisplayPrice(row, row.Key) - number) < 0.001f) continue;
                    next = old with { Price = number };
                    break;
                case BatchField.Color:
                    if (old.Tint is Color c && ColorUtility.ToHtmlStringRGB(c) == ColorUtility.ToHtmlStringRGB(tint)) continue;
                    next = old with { Tint = tint };
                    break;
                default:
                    if ((old.Level ?? TraitColorLoader.GetOriginalRarityType(row.Def, row.Data.degree)) == level) continue;
                    next = LevelOverrides(row, level);
                    break;
            }
            edits.Add(new(row, old, next));
        }
        if (!CanChangeChance(edits, field, false)) return;
        ConfirmBatch(title, keys.Count, edits.Count, detail,
            () => CommitRows(edits, field, false), () => CommitRows(edits, field, true));
    }

    private static Overrides LevelOverrides(TraitRowData row, RarityType level)
    {
        if (level == RarityType.Unset)
            return new(OriginalChance(row), null, null, level);
        return LevelDefaults(level);
    }

    private static Overrides LevelDefaults(RarityType level)
    {
        var def = TraitRarityDefCache.GetRarityDef(level);
        var custom = Settings.RarityCustomSettingsList.FirstOrDefault(r => r.rarityType == level);
        return new(custom?.customCommonality ?? def.commonality,
            custom?.customMarketValueOffset ?? def.marketValueFactorOffset, custom?.customColor ?? def.GetColor(), level);
    }

    private static float? OriginalChance(TraitRowData row) =>
        Qing_ModSettings.originalCommonalities.TryGetValue(row.Data, out var value) ? value : null;

    private static bool CanChangeChance(List<RowEdit> edits, BatchField field, bool undo)
    {
        if (field is not (BatchField.Chance or BatchField.Level)) return true;
        int delta = 0;
        foreach (var edit in edits)
        {
            var row = edit.Row;
            float target = (undo ? edit.Before : edit.After).Chance ?? OriginalChance(row) ?? 0;
            if (target > 0) delta++;
            if (Settings.GetCommonalityForKey(row.Def, row.Data, row.Key) > 0) delta--;
        }
        if (delta >= 0 || Settings.CountActiveTraits() + delta >= 5) return true;
        RejectBatch("QING_Settings_MinActiveWarning");
        return false;
    }

    private static bool CommitRows(List<RowEdit> edits, BatchField field, bool undo)
    {
        if (!CanChangeChance(edits, field, undo)) return false;
        foreach (var edit in edits)
        {
            string key = edit.Row.Key;
            var value = undo ? edit.Before : edit.After;
            if (field is BatchField.Chance or BatchField.Level) SetOverride(Settings.TraitCommonalities, key, value.Chance);
            if (field is BatchField.Price or BatchField.Level) SetOverride(Settings.TraitMarketValues, key, value.Price);
            if (field is BatchField.Color or BatchField.Level) SetOverride(Settings.CustomTraitColors, key, value.Tint);
            if (field == BatchField.Level) SetOverride(Settings.CustomTraitRarities, key, value.Level);
        }
        if (field is BatchField.Chance or BatchField.Level)
        {
            TraitPoolRegistry.InvalidateCache();
            Settings.ApplySettings();
        }
        if (field is BatchField.Price or BatchField.Level) Settings.ApplyPriceSettings();
        if (field is BatchField.Color or BatchField.Level)
        {
            Qing_PatchManager.TraitDegreeData_LabelCap_Patch.ClearColorCache();
            Settings.ApplyColorSettings();
            var changed = edits.ToDictionary(e => e.Row.Key);
            for (int i = 0; i < allRows.Count; i++)
            {
                var row = allRows[i];
                if (!changed.TryGetValue(row.Key, out var edit)) continue;
                row.Label = undo ? edit.Row.Label : row.Data.label ?? row.OriginalLabel;
                allRows[i] = row;
            }
        }
        Settings.Write();
        return true;
    }

    private void PreviewTagBatch(string input)
    {
        var tags = ParsePasteTags(input);
        if (tags.Count == 0) { RejectBatch("QING_TraitTag_MsgPasteInvalid"); return; }
        var defs = GetFilteredPickerTraits().Select(e => e.Def).DistinctBy(d => d.defName).ToList();
        var affected = defs.Where(d => !TraitPoolRegistry.GetTagsFor(d).SetEquals(tags))
            .Select(d => d.defName).ToHashSet();
        // 保存原始接管标记，包括无记录和显式空集合两种情况。
        var before = Settings.TraitTagAssignments.Where(a => a != null && affected.Contains(a.traitDefName))
            .Select(a => new TraitTagAssignment { traitDefName = a.traitDefName, overrideXml = a.overrideXml, tagKeys = [.. a.tagKeys] }).ToList();
        var after = affected.Select(name => new TraitTagAssignment
            { traitDefName = name, overrideXml = true, tagKeys = [.. tags] }).ToList();
        string names = string.Join(", ", tags.Take(6).Select(t => TraitPoolUtility.GetTagLabel(t)));
        string title = "QING_Batch_Tags".Translate(tags.Count, names + (tags.Count > 6 ? "…" : "")).ToString();
        ConfirmBatch(title, defs.Count, affected.Count, "\n\n" + "QING_Batch_Shared".Translate().ToString(),
            () => Replace(after), () => Replace(before));

        bool Replace(List<TraitTagAssignment> records)
        {
            Settings.TraitTagAssignments.RemoveAll(a => a != null && affected.Contains(a.traitDefName));
            Settings.TraitTagAssignments.AddRange(records);
            TraitPoolRegistry.InvalidateCache();
            Settings.Write();
            return true;
        }
    }
}
