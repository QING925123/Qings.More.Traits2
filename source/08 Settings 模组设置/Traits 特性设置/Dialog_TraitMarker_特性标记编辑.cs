#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Marker = QING_Traits.TraitMarkerRegistry.Marker;

namespace QING_Traits;

public partial class Qing_Mod
{
    private sealed class Dialog_TraitMarker : Window_QingBase
    {
        private readonly List<TagPickerEntry> choices = [];
        private readonly bool editing;
        private string query = "", key = "", label = "", icon = TraitMarkerIconLoader.Fallback;
        private bool enabled = true, pulse;
        private int priority = 100;

        public override Vector2 InitialSize => new(620f, 520f);

        internal Dialog_TraitMarker(Marker? marker)
        {
            resizeable = doCloseButton = closeOnAccept = false;
            absorbInputAroundWindow = true;
            editing = marker != null;
            if (marker == null) { Filter(); return; }
            key = marker.Rule.key;
            icon = marker.Rule.icon;
            label = marker.Label;
            enabled = marker.Enabled(Settings);
            priority = marker.Rule.priority;
            pulse = marker.Rule.pulse;
        }

        private void Filter()
        {
            choices.Clear();
            scrollPosition.y = 0;
            foreach (var entry in GetTagPickerEntriesByRefreshRate())
            {
                if (!entry.PlainLabel.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !entry.Def.defName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !entry.ModSource.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                if (TraitMarkerRegistry.FindMarker(TraitMarkerRegistry.Key(entry.Def, entry.Data)) == null)
                    choices.Add(entry);
            }
        }

        private void Pick(Rect r)
        {
            QingUI.Label(new Rect(0, 0, r.width - 28, 36), MarkerText("Choose"), QingTheme.AccentCyan, GameFont.Medium);
            string q = Widgets.TextField(new Rect(0, 44, r.width, 32), query);
            if (q != query) { query = q; Filter(); }
            Rect outer = new(0, 88, r.width, r.height - 90);
            if (choices.Count == 0) { DrawEmptyState(outer, MarkerText("Empty")); return; }
            float w = r.width - 20;
            Widgets.BeginScrollView(outer, ref scrollPosition, new Rect(0, 0, w, choices.Count * 40));
            for (int i = Math.Max(0, (int)(scrollPosition.y / 40)); i < choices.Count && i * 40 < scrollPosition.y + outer.height; i++)
            {
                var e = choices[i];
                Rect row = new(0, i * 40, w, 38);
                QingUI.RowHover(row);
                QingUI.Label(new Rect(6, row.y, w * .5f - 8, 38), e.PlainLabel, QingTheme.TextMain);
                QingUI.Label(new Rect(w * .5f, row.y, w * .5f, 38), e.ModSource, QingTheme.TextMuted, GameFont.Tiny);
                TooltipHandler.TipRegion(row, e.Def.defName);
                if (!Widgets.ButtonInvisible(row)) continue;
                key = TraitMarkerRegistry.Key(e.Def, e.Data);
                label = e.PlainLabel;
            }
            Widgets.EndScrollView();
        }

        public override void DoWindowContents(Rect r)
        {
            if (key.Length == 0) { Pick(r); return; }
            float w = r.width;
            QingUI.Label(new Rect(0, 0, w - 30, 36), MarkerText(editing ? "Edit" : "Add"), QingTheme.AccentCyan, GameFont.Medium);
            QingUI.Label(new Rect(0, 48, w - 150, 38), label, QingTheme.TextMain, GameFont.Medium);
            if (!editing && QingUIControls.Button(new Rect(w - 148, 48, 148, 34), MarkerText("Reselect")))
                key = "";
            TraitMarkerIconLoader.Resolve(icon).Draw(new Rect(4, 102, 72, 72));
            if (QingUIControls.Button(new Rect(94, 104, w - 94, 36), MarkerText("ChangeIcon")))
                Find.WindowStack.Add(new Dialog_MarkerIconLibrary(value => icon = value));
            QingUI.Label(new Rect(94, 144, w - 94, 34), TraitMarkerIconLoader.IsMissing(icon)
                ? MarkerText("Missing") : Dialog_MarkerIconLibrary.IconName(icon), QingTheme.TextMuted);
            QingUIControls.Toggle(new Rect(0, 198, w, 36), MarkerText("Enabled"), ref enabled);
            QingUIControls.Toggle(new Rect(0, 242, w, 36), MarkerText("Pulse"), ref pulse);
            QingUI.Label(new Rect(0, 290, w, 34), "QING_Marker_Priority".Translate(priority), QingTheme.TextMain);
            priority = Mathf.RoundToInt(QingUIControls.Slider(new Rect(0, 328, w, 32), priority,
                Math.Min(0, priority), Math.Max(200, priority), 1376, QingTheme.AccentCyan));
            if (QingUIControls.Button(new Rect(0, r.height - 40, w * .48f, 38), MarkerText("Cancel"))) Close();
            if (QingUIControls.Button(new Rect(w * .52f, r.height - 40, w * .48f, 38), MarkerText("Save"), true))
            {
                Settings.MarkerRules.RemoveAll(rule => rule == null || rule.key == key);
                Settings.MarkerRules.Add(new() { key = key, icon = icon, pulse = pulse, priority = priority });
                Settings.TraitMarkerOverrides[key] = enabled;
                SaveMarkers();
                Close();
            }
        }
    }
}
