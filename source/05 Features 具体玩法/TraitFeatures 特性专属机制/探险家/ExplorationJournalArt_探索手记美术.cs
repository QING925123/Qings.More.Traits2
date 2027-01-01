using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>心得详情保留原图。图鉴按定义类型和名称取独立插画，坐标按左上到右下排列。</summary>
internal static class ExplorationJournalArt
{
    private static readonly CachedTexture Atlas = new("UI/ExplorerJournal/Landscapes");

    // 只保存资源元数据，没有存档、地图或角色引用。实际绘制第一张可见卡片时才请求对应图集。
    private enum Pack { Core, Anomaly, Odyssey }
    internal sealed class Sheet(string name)
    {
        private CachedTexture cache;
        internal Texture2D Texture => (cache ??= new CachedTexture("UI/ExplorerJournal/" + name)).Texture;
    }

    internal readonly struct Illustration
    {
        private readonly Sheet sheet;
        private readonly Rect uv;

        internal Illustration(Sheet source, Rect coordinates)
        {
            sheet = source;
            uv = coordinates;
        }

        internal void Draw(Rect rect, bool dim)
        {
            // 未登记的第三方条目和旧档已卸载定义保留名称，不冒用其他地点的风景。
            if (sheet == null)
            {
                Widgets.DrawBoxSolid(rect, new Color(.14f, .22f, .24f));
                Widgets.Label(rect.ContractedBy(8), "?");
            }
            else GUI.DrawTextureWithTexCoords(rect, sheet.Texture, uv, true);
            if (dim) Widgets.DrawBoxSolid(rect, new Color(.03f, .07f, .1f, .72f));
        }
    }

    private static readonly Dictionary<(Type, string), Illustration> Cards = new(157);

    static ExplorationJournalArt()
    {
        Register<BiomeDef>("CoreBiomes", 3, Pack.Core,
            "BorealForest", "Tundra", "ColdBog",
            "IceSheet", "SeaIce", "Underground",
            "TemperateForest", "TemperateSwamp", "TropicalRainforest",
            "TropicalSwamp", "AridShrubland", "Desert",
            "ExtremeDesert", "Ocean", "Lake");
        Register<BiomeDef>("OdysseyBiomes", 1, Pack.Odyssey,
            "GlacialPlain",
            "Glowforest",
            "Grasslands",
            "LavaField",
            "Scarlands",
            "Space",
            "Orbit");
        Register<BiomeDef>("AnomalyBiomes", 1, Pack.Anomaly,
            "Labyrinth",
            "MetalHell",
            "Undercave");
        Register<TileMutatorDef>("CoreTerrain", 1, Pack.Core,
            "Mountain",
            "Caves",
            "Coast",
            "River",
            "UndergroundCave");
        Register<LandmarkDef>("Landmarks", 5, Pack.Odyssey,
            "Oasis", "Lake", "LakeWithIsland", "LakeWithIslands", "Pond",
            "DryLake", "ToxicLake", "Wetland", "HotSprings", "Archipelago",
            "CoastalIsland", "Peninsula", "Bay", "Cove", "Fjord",
            "CoastalAtoll", "Iceberg", "Valley", "Cavern", "Chasm",
            "Crevasse", "Plateau", "IceDunes", "Cliffs", "Hollow",
            "Basin", "TerraformingScar", "LavaLake", "LavaCrater", "LavaFlow",
            "Dunes", "Ruins", "FrozenRuins", "AncientSmokeVent", "AncientToxVent",
            "AncientHeatVent", "AncientQuarry", "AbandonedColonyTribal", "AbandonedColonyOutlander", "Harbor",
            "AncientLaunchSite", "AncientGarrison", "AncientWarehouse", "AncientChemfuelRefinery", "AncientInfestedSettlement");
        Register<TileMutatorDef>("TerrainA", 6, Pack.Odyssey,
            "AncientGarrison", "AncientWarehouse", "AncientChemfuelRefinery", "AncientInfestedSettlement", "AncientLaunchSite", "AncientRuins",
            "AncientRuins_Frozen", "AncientQuarry", "AncientSmokeVent", "AncientToxVent", "AncientHeatVent", "AbandonedColonyTribal",
            "AbandonedColonyOutlander", "Harbor", "Stockpile", "AncientUplink", "AnimalLife_Increased", "AnimalLife_Decreased",
            "AnimalHabitat", "PlantLife_Increased", "PlantLife_Decreased", "PlantGrove", "WildPlants", "WildTropicalPlants",
            "Junkyard", "SteamGeysers_Increased", "MineralRich", "ArcheanTrees", "FoggyMutator", "SunnyMutator",
            "WetClimate", "WindyMutator", "Pollution_Increased", "Fish_Increased", "Fish_Decreased", "DryGround",
            "ObsidianDeposits", "Headwater", "RiverConfluence", "RiverIsland", "RiverDelta", "Lake");
        Register<TileMutatorDef>("TerrainB", 5, Pack.Odyssey,
            "LakeWithIsland", "LakeWithIslands", "Pond", "Oasis", "DryLake",
            "ToxicLake", "Wetland", "HotSprings", "Valley", "Cavern",
            "Chasm", "Crevasse", "Plateau", "IceDunes", "Cliffs",
            "Hollow", "Basin", "TerraformingScar", "Lakeshore", "Archipelago",
            "CoastalIsland", "Peninsula", "Bay", "Cove", "CoastalAtoll",
            "Iceberg", "Fjord", "LavaLake", "LavaCrater", "LavaFlow",
            "LavaCaves", "IceCaves", "CaveLakes", "Marshy", "Sandy",
            "Fertile", "Muddy", "MixedBiome", "Dunes", "InsectMegahive");
    }

    private static void Register<T>(string name, int columns, Pack pack, params string[] ids) where T : Def
    {
        if ((pack == Pack.Anomaly && !ModsConfig.AnomalyActive) ||
            (pack == Pack.Odyssey && !ModsConfig.OdysseyActive)) return;
        var sheet = new Sheet(name);
        int rows = ids.Length / columns;
        for (int i = 0; i < ids.Length; i++)
        {
            // 纹理坐标从左下角起算，向内收约 1% 避免缩放时采到相邻插画。
            var uv = new Rect((i % columns + .01f) / columns, 1f - (i / columns + .99f) / rows,
                .98f / columns, .98f / rows);
            Cards.Add((typeof(T), ids[i]), new Illustration(sheet, uv));
        }
    }

    internal static Illustration CardFor<T>(T def) where T : Def =>
        Cards.GetValueOrDefault((typeof(T), def.defName));

    internal static int Scene(string id) => id switch
    {
        "Cold" => 2, "Hot" => 3, "Jungle" => 4, "Under" => 5,
        "Spring" => 6, "Spa" => 7, "Poison" => 8, "Lava" => 9,
        "Ice" => 10, "Quarry" => 11, "Rocket" => 12, "Cavern" => 13, "Orbit" => 14,
        _ => 1
    };

    internal static void Draw(Rect rect, int index)
    {
        float w = 0.326f, h = 0.193f;
        float aspect = rect.width / rect.height;
        if (w > aspect * h) w = aspect * h;
        else h = w / aspect;
        var uv = new Rect((index % 3 + 0.5f) / 3 - w / 2, 1 - (index / 3 + 0.5f) / 5 - h / 2, w, h);
        GUI.DrawTextureWithTexCoords(rect, Atlas.Texture, uv, true);
    }
}
