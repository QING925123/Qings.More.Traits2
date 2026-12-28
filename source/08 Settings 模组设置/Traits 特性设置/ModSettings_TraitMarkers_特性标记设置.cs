#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using Marker = QING_Traits.TraitMarkerRegistry.Marker;

namespace QING_Traits;

public partial class Qing_Mod
{
    private Vector2 markerScroll;
    private string markerSearch = "";
    private readonly List<Marker> markerRows = [];

    internal static string MarkerText(string key) => ("QING_Marker_" + key).Translate().ToString();

    private static void SaveMarkers()
    {
        TraitMarkerRegistry.Rebuild();
        TraitMarkerIconLoader.ReleasePreviews();
        Settings.Write();
    }

    private static void RestoreMarkers()
    {
        Settings.MarkerRules.Clear();
        Settings.TraitMarkerOverrides.Clear();
        Settings.MarkPlayerPawns = false;
        Settings.MarkHostiles = Settings.MarkNeutrals = Settings.ShowTraitMarkers = true;
        Settings.TraitMarkerSize = 22;
        SaveMarkers();
    }

    private static void RemoveMarker(string key)
    {
        Settings.MarkerRules.RemoveAll(r => r == null || r.key == key);
        Settings.TraitMarkerOverrides.Remove(key);
        SaveMarkers();
    }

    private void DrawTraitMarkerSettings(Rect area)
    {
        float w = area.width;
        Rect At(float x, float y, float width) => new(area.x + x, area.y + y, width, 32f);
        bool changed = QingUIControls.Toggle(At(0, 0, w * .48f), "QING_Settings_Markers_Enable".Translate(),
            ref Settings.ShowTraitMarkers, "QING_Settings_Markers_Tip");
        QingUI.Label(At(w * .5f, 0, 145f), "QING_Settings_Markers_Size".Translate(Settings.TraitMarkerSize), QingTheme.TextMain);
        Settings.TraitMarkerSize = Mathf.RoundToInt(QingUIControls.Slider(At(w * .5f + 145f, 0, w * .5f - 150f),
            Settings.TraitMarkerSize, 14f, 36f, 1375, QingTheme.AccentCyan));

        changed |= QingUIControls.Toggle(At(0, 36, w * .25f), "QING_Settings_Markers_Hostile".Translate(), ref Settings.MarkHostiles);
        changed |= QingUIControls.Toggle(At(w * .26f, 36, w * .4f), "QING_Settings_Markers_Player".Translate(), ref Settings.MarkPlayerPawns);
        changed |= QingUIControls.Toggle(At(w * .67f, 36, w * .33f), "QING_Settings_Markers_Neutral".Translate(), ref Settings.MarkNeutrals);

        if (QingUIControls.Button(At(0, 80, w * .19f), MarkerText("Add"), true))
            Find.WindowStack.Add(new Dialog_TraitMarker(null));
        if (QingUIControls.Button(At(w * .20f, 80, w * .18f), MarkerText("Library")))
            Find.WindowStack.Add(new Dialog_MarkerIconLibrary(null));
        if (QingUIControls.Button(At(w * .39f, 80, w * .21f), MarkerText("Reset")))
            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(MarkerText("ResetConfirm"), RestoreMarkers));
        QingUI.Label(At(w * .62f, 80, 64), MarkerText("Search"), QingTheme.TextMain);
        string query = Widgets.TextField(At(w * .62f + 64f, 80, w * .38f - 64f), markerSearch);
        if (markerSearch != query) { markerScroll.y = 0; markerSearch = query; }

        markerRows.Clear();
        foreach (var item in TraitMarkerRegistry.Entries)
            if (item.Label.Contains(markerSearch, StringComparison.OrdinalIgnoreCase) ||
                item.Rule.key.Contains(markerSearch, StringComparison.OrdinalIgnoreCase)) markerRows.Add(item);

        Rect outer = new(area.x, area.y + 124f, w, Math.Max(1, area.height - 124f));
        float width = w - 20f;
        const float row = 46f;
        markerScroll.y = Math.Clamp(markerScroll.y, 0, Math.Max(0, markerRows.Count * row - outer.height));
        Widgets.BeginScrollView(outer, ref markerScroll, new Rect(0, 0, width, markerRows.Count * row));
        for (int i = Math.Max(0, (int)(markerScroll.y / row)); i < markerRows.Count && i * row < markerScroll.y + outer.height; i++)
        {
            var item = markerRows[i];
            float y = i * row;
            if (i % 2 == 0) Widgets.DrawLightHighlight(new Rect(0, y, width, row));
            item.Icon.Draw(new Rect(6, y + 7, 32, 32));
            bool enabled = item.Enabled(Settings);
            if (QingUIControls.Toggle(new Rect(44, y + 5, width - 344, 36), item.Label, ref enabled))
            {
                Settings.TraitMarkerOverrides[item.Rule.key] = enabled;
                changed = true;
            }
            bool missing = TraitMarkerIconLoader.IsMissing(item.Rule.icon);
            QingUI.Label(new Rect(width - 285, y + 5, 110, 36),
                MarkerText(missing ? "Missing" : item.BuiltIn ? "BuiltIn" : "Custom"), QingTheme.TextMain);
            if (QingUIControls.Button(new Rect(width - 175, y + 7, 80, 32), MarkerText("Edit")))
                Find.WindowStack.Add(new Dialog_TraitMarker(item));
            if (QingUIControls.Button(new Rect(width - 90, y + 7, 86, 32), MarkerText(item.BuiltIn ? "Restore" : "Delete")))
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    (item.BuiltIn ? "QING_Marker_RestoreOne" : "QING_Marker_DeleteOne").Translate(item.Label),
                    () => RemoveMarker(item.Rule.key)));
        }
        Widgets.EndScrollView();
        if (markerRows.Count == 0) QingUI.Label(outer, MarkerText("Empty"), QingTheme.TextMain);
        if (changed) Settings.Write();
    }
}
