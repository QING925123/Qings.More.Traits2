#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Verse;

namespace QING_Traits;

internal static class TraitMarkerIconLoader
{
    internal const string FolderPrefix = "file:";
    internal const string Root = "UI/TraitMarkers/";
    internal const string Fallback = "preset:Warning";
    private static readonly string[] StandardAtlas = [
        Fallback, "preset:Fire", "preset:Skull", "preset:Shield", "preset:Medical", "preset:Star",
    ];
    private static readonly string[] ThreatAtlas = [
        "preset:Reiatsu", "preset:FlameReturn", "preset:Parasite", "preset:FleshSplit",
        "preset:RatSwarm", "preset:Shambler", "preset:AcidBlood", "preset:Quills"
    ];
    internal static readonly string[] Presets = [
        .. StandardAtlas, Root + "Bomb", Root + "BombHigh", Root + "BombToxic", .. ThreatAtlas,
        Root + "SulfurSailor", Root + "PlagueBearer"
    ];

    internal readonly record struct Icon(Texture2D Texture, int Cell = -1, int Columns = 3)
    {
        internal void Draw(Rect rect)
        {
            if (Texture == null) return;
            if (Cell >= 0)
            {
                // 图集按左上到右下排列。1.7 的 GUI 纹理坐标从左下开始。
                GUI.DrawTextureWithTexCoords(rect, Texture,
                    new Rect((Cell % Columns) / (float)Columns, Cell < Columns ? 0.5f : 0f, 1f / Columns, 0.5f));
            }
            else GUI.DrawTexture(rect, Texture, ScaleMode.ScaleToFit);
        }
    }

    private static readonly Dictionary<string, Icon> Cache = [];
    private static readonly HashSet<string> Missing = [];
    internal static string DirectoryPath => Path.Combine(GenFilePaths.ConfigFolderPath, "Qing_MoreTraits", "TraitMarkers", "Icons");
    internal static bool IsMissing(string key) => Missing.Contains(key);

    internal static Icon Resolve(string key)
    {
        if (Cache.TryGetValue(key, out var icon)) return icon;
        int cell = Array.IndexOf(StandardAtlas, key);
        if (cell >= 0)
            icon = new(ContentFinder<Texture2D>.Get(Root + "QING_MarkerAtlas", false), cell);
        else if ((cell = Array.IndexOf(ThreatAtlas, key)) >= 0)
            icon = new(ContentFinder<Texture2D>.Get(Root + "QING_ThreatAtlas", false), cell, 4);
        else if (key.StartsWith(FolderPrefix, StringComparison.Ordinal))
        {
            try
            {
                string file = key[FolderPrefix.Length..];
                if (file == Path.GetFileName(file) && !Path.IsPathRooted(file))
                    icon = new(Decode(ReadPng(Path.Combine(DirectoryPath, file))));
            }
            catch (Exception) { /* 文件被移动、损坏或不可读时仍保留配置 */ }
        }
        else if (!string.IsNullOrWhiteSpace(key))
            icon = new(ContentFinder<Texture2D>.Get(key, false));

        if (icon.Texture == null && key != Fallback)
        {
            Missing.Add(key);
            icon = Resolve(Fallback);
        }
        return Cache[key] = icon;
    }

    // 在交给引擎解码之前限制文件和 IHDR 尺寸，避免预览误载大图。
    private static byte[] ReadPng(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        using var input = File.OpenRead(path);
        if (input.Length is < 33 or > 8388608) throw new InvalidDataException();
        byte[] bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        if (BinaryPrimitives.ReadUInt64BigEndian(bytes) != 0x89504E470D0A1A0AUL ||
            BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(8)) != 0x0000000D49484452UL ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)) is 0 or > 1024 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20)) is 0 or > 1024)
            throw new InvalidDataException();
        return bytes;
    }

    private static Texture2D Decode(byte[] data)
    {
        var texture = new Texture2D(2, 2);
        try
        {
            if (!texture.LoadImage(data)) throw new InvalidDataException();
            return texture;
        }
        catch
        {
            UnityEngine.Object.Destroy(texture);
            throw;
        }
    }

    internal static string Import(string path)
    {
        var data = ReadPng(path);
        Directory.CreateDirectory(DirectoryPath);
        string name = Path.GetFileName(path);
        var texture = Decode(data);
        try
        {
            string target = Path.Combine(DirectoryPath, name);
            if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.Ordinal))
            {
                string stem = Path.GetFileNameWithoutExtension(path);
                for (int n = 2; File.Exists(target); n++)
                {
                    name = $"{stem} ({n}).png";
                    target = Path.Combine(DirectoryPath, name);
                }
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
                output.Write(data);
            }
        }
        finally { UnityEngine.Object.Destroy(texture); }
        return FolderPrefix + name;
    }

    // 关闭图标库或翻页后回收预览，正在用于地图标记的纹理继续保留。
    internal static void ReleasePreviews(IReadOnlyList<string>? page = null, int start = 0, int end = 0)
    {
        if (page != null && Cache.Count < 32) return;
        HashSet<string> keep = [];
        foreach (var marker in TraitMarkerRegistry.Entries) keep.Add(marker.Rule.icon);
        if (page != null)
            for (int i = start; i < end; i++) keep.Add(page[i]);
        foreach (var (key, icon) in Cache)
        {
            if (!key.StartsWith(FolderPrefix, StringComparison.Ordinal) || keep.Contains(key)) continue;
            if (!Missing.Remove(key)) UnityEngine.Object.Destroy(icon.Texture);
            Cache.Remove(key);
        }
    }

    internal static void Refresh()
    {
        // ContentFinder 的资源归游戏所有，只回收自己解码成功的贴图。
        foreach (var (key, icon) in Cache)
            if (key.StartsWith(FolderPrefix, StringComparison.Ordinal) && !Missing.Contains(key))
                UnityEngine.Object.Destroy(icon.Texture);
        Cache.Clear();
        Missing.Clear();
        TraitMarkerRegistry.Rebuild();
    }
}
