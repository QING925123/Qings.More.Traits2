#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using RimWorld;
using Verse;

namespace QING_Traits.History;

/// <summary>仅保存值，不以强引用延长角色、世界对象和地图的生命周期。</summary>
internal sealed class PawnTraitHistory : IExposable
{
    internal Footprints All = new();
    internal Footprints? Away;
    internal Dictionary<string, ExplorationOrigin>? Origins;
    internal Dictionary<int, BondRecord>? Bonds;
    internal int BondVersion; // 仅用于本局内的聚合缓存失效，不写入存档。

    public void ExposeData()
    {
        Scribe_Deep.Look(ref All, "visits");
        if (Scribe.mode != LoadSaveMode.Saving || Origins is { Count: > 0 })
            Scribe_Collections.Look(ref Origins, "explorationOrigins", LookMode.Value, LookMode.Deep);
        if (Scribe.mode != LoadSaveMode.Saving || Away != null)
            Scribe_Deep.Look(ref Away, "away");
        if (Scribe.mode != LoadSaveMode.Saving || Bonds is { Count: > 0 })
            Scribe_Collections.Look(ref Bonds, "companions", LookMode.Value, LookMode.Deep);
        All ??= new();
        // 旧档的两套集合由 Footprints 独立读回。新档仅在角色层存编号，不修改运行时集合。
        if (Scribe.mode is LoadSaveMode.Saving or LoadSaveMode.LoadingVars)
        {
            LookIds("mapIdsV2", All.Maps, Away?.Maps);
            LookIds("tileIdsV2", All.Tiles, Away?.Tiles);
        }
    }

    // 三段分别为全部履历独有、共有、离家履历独有。正常情况下第三段为空。
    // 旧档各集合互不依赖，不假定地图与地块一一对应，也不强制离家记录是子集。
    private static void LookIds<T>(string key, HashSet<T> all, HashSet<T>? away) where T : struct, INumber<T>
    {
        string? text = null;
        if (Scribe.mode == LoadSaveMode.Saving)
        {
            if (all.Count == 0 && !(away?.Count > 0)) return;
            var buffer = new StringBuilder(Math.Min(8192, 12 + all.Count * 6));
            foreach (var id in all)
                if (away?.Contains(id) != true) AppendId(buffer, id);
            if (away is { Count: > 0 })
            {
                buffer.Append('|');
                int shared = 0;
                foreach (var id in away)
                    if (all.Contains(id))
                    {
                        AppendId(buffer, id);
                        shared++;
                    }
                if (shared != away.Count)
                {
                    buffer.Append('|');
                    foreach (var id in away)
                        if (!all.Contains(id)) AppendId(buffer, id);
                }
            }
            text = buffer.ToString();
        }
        Scribe_Values.Look(ref text, key);
        if (Scribe.mode != LoadSaveMode.LoadingVars || string.IsNullOrEmpty(text)) return;
        var span = text.AsSpan();
        int part = 0;
        foreach (var range in span.Split('|'))
        {
            var section = span[range];
            foreach (var item in section.Split(','))
            {
                var token = section[item];
                if (token.IsEmpty) continue;
                if (part > 2 || !T.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                {
                    Log.Warning($"[QING] 跳过无效履历编号，字段 {key}");
                    continue;
                }
                if (part != 2) all.Add(id);
                if (part != 0) away?.Add(id);
            }
            part++;
        }
    }

    private static void AppendId<T>(StringBuilder buffer, T value) where T : struct, INumber<T>
    {
        Span<char> digits = stackalloc char[20]; // int 与 long，含负号
        if (buffer.Length > 0 && buffer[buffer.Length - 1] != '|') buffer.Append(',');
        if (!value.TryFormat(digits, out int length, default, CultureInfo.InvariantCulture))
            throw new InvalidOperationException("履历编号超出整数范围");
        buffer.Append(digits[..length]);
    }

    internal BondRecord Remember(Pawn animal)
    {
        Bonds ??= new();
        if (!Bonds.TryGetValue(animal.thingIDNumber, out var row) || row == null)
        {
            BondVersion++;
            Bonds[animal.thingIDNumber] = row = new BondRecord { Race = animal.def.defName, Kind = animal.kindDef.defName };
        }
        return row;
    }
}

/// <summary>每条探索心得最多存一次来源。任务地图消失、卸载 DLC 后仍可读，不持有地图引用。</summary>
internal sealed class ExplorationOrigin : IExposable
{
    internal int mapId, ticks, layer = -1, tile = -1;
    internal string place = "", biome = "";

    public void ExposeData()
    {
        Scribe_Values.Look(ref mapId, "mapId");
        Scribe_Values.Look(ref ticks, "ticks");
        Scribe_Values.Look(ref layer, "layer", -1);
        Scribe_Values.Look(ref tile, "tile", -1);
        Scribe_Values.Look(ref place, "place", "");
        Scribe_Values.Look(ref biome, "biome", "");
    }
}

/// <summary>首次访问时取地图属性。非基地按到访当时归类，后来定居不撤销经历。</summary>
internal sealed class Footprints : IExposable
{
    internal HashSet<int> Maps = [];
    internal HashSet<long> Tiles = [];
    internal HashSet<string> Biomes = [], Landmarks = [], Mutators = [];
    internal bool Space;

    internal void Visit(Map map)
    {
        if (map.uniqueID < 0 || Maps.Contains(map.uniqueID)) return;
        var tile = map.Tile;
        if (!map.IsPocketMap && !tile.Valid) return;
        var info = map.TileInfo;
        if (info == null) return;
        Maps.Add(map.uniqueID);
        if (map.Biome is { } biome)
        {
            Biomes.Add(biome.defName);
            if (!Space && GameComponent_HediffExtension.GetMapSpaceStatus(map)) Space = true;
        }
        if (info.mutatorsNullable is { } mutators)
            foreach (var m in mutators)
                if (m != null) Mutators.Add(m.defName);
        // 口袋地图没有独立世界地块。地表与轨道的地块编号可能相同。
        if (map.IsPocketMap || !tile.Valid) return;
        Tiles.Add(((long)tile.Layer.LayerID << 32) | (uint)tile.tileId);
        if (ModsConfig.OdysseyActive && info.Landmark?.def is { } landmark)
            Landmarks.Add(landmark.defName);
    }

    public void ExposeData()
    {
        bool saving = Scribe.mode == LoadSaveMode.Saving;
        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            Scribe_Collections.Look(ref Maps, "maps", LookMode.Value);
            Scribe_Collections.Look(ref Tiles, "tiles", LookMode.Value);
        }
        if (!saving || Biomes.Count != 0) Scribe_Collections.Look(ref Biomes, "biomes", LookMode.Value);
        if (!saving || Landmarks.Count != 0) Scribe_Collections.Look(ref Landmarks, "landmarks", LookMode.Value);
        if (!saving || Mutators.Count != 0) Scribe_Collections.Look(ref Mutators, "mutators", LookMode.Value);
        Scribe_Values.Look(ref Space, "space");
        Maps ??= [];
        Tiles ??= [];
        Biomes ??= [];
        Landmarks ??= [];
        Mutators ??= [];
    }
}

internal sealed class BondRecord : IExposable
{
    internal string Race = "", Kind = "";
    internal int Deaths;
    internal bool Lost;

    public void ExposeData()
    {
        Scribe_Values.Look(ref Race, "race", "");
        Scribe_Values.Look(ref Kind, "kind", "");
        Scribe_Values.Look(ref Deaths, "deaths");
        Scribe_Values.Look(ref Lost, "lost");
    }
}
