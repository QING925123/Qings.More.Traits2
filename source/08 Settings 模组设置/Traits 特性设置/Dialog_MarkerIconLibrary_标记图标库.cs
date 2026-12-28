#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;
using Verse;
using Icons = QING_Traits.TraitMarkerIconLoader;

namespace QING_Traits;

internal sealed class Dialog_MarkerIconLibrary : Window_QingBase
{
    private readonly Action<string>? select;
    private readonly List<string> local = [];
    private readonly List<(string path, bool folder)> files = [];
    private string path = "", status = "";
    private bool browsing, showLocal;
    private static string T(string key) => Qing_Mod.MarkerText(key);
    public override Vector2 InitialSize => new(690, 550);

    internal Dialog_MarkerIconLibrary(Action<string>? select)
    {
        this.select = select;
        resizeable = doCloseButton = closeOnAccept = false;
        absorbInputAroundWindow = true;
        ReadLibrary();
    }

    public override void PostClose()
    {
        base.PostClose();
        Icons.ReleasePreviews();
    }

    private int previewStart = -1;

    internal static string IconName(string key)
    {
        if (key.StartsWith(Icons.FolderPrefix, StringComparison.Ordinal))
            return key[Icons.FolderPrefix.Length..];
        return Array.IndexOf(Icons.Presets, key) >= 0 ? T("Icon_" + key.Split('/', ':')[^1]) : key;
    }

    private static IEnumerable<string> Pngs(string folder) =>
        Directory.EnumerateFiles(folder).Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

    private void ReadLibrary()
    {
        local.Clear();
        try
        {
            Directory.CreateDirectory(Icons.DirectoryPath);
            foreach (var file in Pngs(Icons.DirectoryPath))
                local.Add(Icons.FolderPrefix + Path.GetFileName(file));
        }
        catch (Exception) { status = T("FolderError"); }
    }

    private void Browse(string folder)
    {
        browsing = true;
        status = "";
        scrollPosition.y = 0;
        files.Clear();
        path = folder;
        try
        {
            if (folder.Length == 0)
            {
                foreach (string drive in Directory.GetLogicalDrives()) files.Add((drive, true));
                return;
            }
            foreach (string sub in Directory.EnumerateDirectories(folder).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                files.Add((sub, true));
            foreach (string file in Pngs(folder)) files.Add((file, false));
        }
        catch (Exception) { status = T("FolderError"); }
    }

    private void Import(string file)
    {
        try
        {
            string key = Icons.Import(file);
            Icons.Refresh();
            browsing = false;
            showLocal = true;
            scrollPosition.y = 0;
            status = T("Imported") + " " + IconName(key);
            ReadLibrary();
            if (select != null) { select(key); Close(); }
        }
        catch (Exception) { status = T("ImportError"); }
    }

    private void DrawBrowser(Rect r)
    {
        float w = r.width;
        if (QingUIControls.Button(new Rect(0, 44, 98, 32), T("Back")))
        {
            browsing = false;
            status = "";
            scrollPosition.y = 0;
            return;
        }
        if (QingUIControls.Button(new Rect(104, 44, 98, 32), T("Up")))
        {
            try { Browse(path.Length == 0 ? "" : Directory.GetParent(path)?.FullName ?? ""); }
            catch (Exception) { status = T("FolderError"); }
        }
        if (QingUIControls.Button(new Rect(208, 44, 100, 32), T("Drives"))) Browse("");
        if (QingUIControls.Button(new Rect(314, 44, 110, 32), T("Pictures")))
            Browse(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        if (QingUIControls.Button(new Rect(430, 44, w - 430, 32), T("Desktop")))
            Browse(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        path = Widgets.TextField(new Rect(0, 84, w - 108, 32), path);
        if (QingUIControls.Button(new Rect(w - 102, 84, 102, 32), T("Go")))
        {
            path = path.Trim().Trim('"');
            if (File.Exists(path)) { Import(path); return; }
            Browse(path);
        }
        Rect area = new(0, 126, w, r.height - 182);
        (string path, bool folder)? selected = null;
        Widgets.BeginScrollView(area, ref scrollPosition, new Rect(0, 0, w - 20, files.Count * 34));
        for (int i = Math.Max(0, (int)(scrollPosition.y / 34)); i < files.Count && i * 34 < scrollPosition.y + area.height; i++)
        {
            var item = files[i];
            Rect row = new(0, i * 34, w - 20, 32);
            QingUI.RowHover(row);
            string name = Path.GetFileName(item.path);
            if (name.Length == 0) name = item.path;
            QingUI.Label(row, (item.folder ? "[+]  " : "PNG   ") + name, item.folder ? QingTheme.AccentCyan : QingTheme.TextMain);
            if (Widgets.ButtonInvisible(row)) selected = item;
        }
        Widgets.EndScrollView();
        if (selected is { } choice)
        {
            if (choice.folder) Browse(choice.path);
            else Import(choice.path);
        }
    }

    public override void DoWindowContents(Rect r)
    {
        float w = r.width;
        QingUI.Label(new Rect(0, 0, w - 36, 36), T(browsing ? "Import" : "Library"), QingTheme.AccentCyan, GameFont.Medium);
        if (browsing) DrawBrowser(r);
        else
        {
            if (QingUIControls.Button(new Rect(0, 44, w * .19f, 34), T("Presets"), toggled: !showLocal))
            { showLocal = false; status = ""; scrollPosition.y = 0; }
            if (QingUIControls.Button(new Rect(w * .20f, 44, w * .18f, 34), T("Local"), toggled: showLocal))
            { showLocal = true; status = ""; scrollPosition.y = 0; }
            if (QingUIControls.Button(new Rect(w * .39f, 44, w * .19f, 34), T("Import"), true))
            { Browse(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); return; }
            if (QingUIControls.Button(new Rect(w * .59f, 44, w * .23f, 34), T("Folder")))
            {
                try { Process.Start(new ProcessStartInfo(Icons.DirectoryPath) { UseShellExecute = true }); }
                catch (Exception) { status = T("FolderError"); }
            }
            if (QingUIControls.Button(new Rect(w * .83f, 44, w * .17f, 34), T("Refresh")))
            {
                status = "";
                Icons.Refresh();
                ReadLibrary();
                showLocal = true;
                scrollPosition.y = 0;
            }
            IReadOnlyList<string> keys = showLocal ? local : Icons.Presets;
            Rect area = new(0, 96, w, r.height - 150);
            if (keys.Count == 0) DrawEmptyState(area, T("NoIcons"));
            float tile = (w - 20) / 4;
            const int height = 112;
            Widgets.BeginScrollView(area, ref scrollPosition, new Rect(0, 0, w - 20, (keys.Count + 3) / 4 * height));
            int first = Math.Max(0, (int)(scrollPosition.y / height) * 4);
            int end = Math.Min(keys.Count, first + 4 * (2 + (int)(area.height / height)));
            if (showLocal && previewStart != first)
            {
                Icons.ReleasePreviews(keys, first, end);
                previewStart = first;
            }
            for (int i = first; i < end; i++)
            {
                string key = keys[i];
                Rect rect = new(i % 4 * tile, i / 4 * height, tile - 4, height - 4);
                QingUI.RowHover(rect);
                Icons.Resolve(key).Draw(new Rect(rect.center.x - 32, rect.y + 6, 64, 64));
                bool missing = Icons.IsMissing(key);
                string name = IconName(key);
                TooltipHandler.TipRegion(rect, name);
                QingUI.Label(new Rect(rect.x, rect.y + 72, rect.width, 30),
                    missing ? T("Missing") : name.Length > 18 ? name[..15] + "…" : name,
                    QingTheme.TextMain, GameFont.Small, TextAnchor.MiddleCenter);
                if (Widgets.ButtonInvisible(rect))
                {
                    if (missing) status = T("ImportError");
                    else if (select != null) { select(key); Close(); }
                    else status = name;
                }
            }
            Widgets.EndScrollView();
        }
        QingUI.Label(new Rect(0, r.height - 50, w, 48), status.Length == 0 ? T("Hint") : status, QingTheme.TextMuted);
    }
}
