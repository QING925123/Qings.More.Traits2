using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace QING_Traits
{
    /// <summary>三档营救任务专用，保留原版行程范围、可达性和世界对象检查。</summary>
    public class QING_QuestNode_PrisonFortressTile : QuestNode_GetSiteTile
    {
        public PrefabDef prefab = null!;

        protected override bool TestRunInt(Slate slate) => SelectSite(slate);

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            if (slate.TryGet<PlanetTile>(storeAs.GetValue(slate), out var selected) && selected.Valid)
                return;
            if (!SelectSite(slate))
                LogUtil.Error($"[QING堡垒] {prefab.defName} 未找到可通行的陆地站点。");
        }

        private bool SelectSite(Slate slate)
        {
            var origin = (slate.Get<Map>("map") ?? Find.RandomSurfacePlayerHomeMap)?.Tile ?? PlanetTile.Invalid;
            if (origin.Valid && origin.LayerDef.isSpace)
                origin = PlanetTile.Invalid;
            IntRange range = slate.Get("siteDistRange", new IntRange(7, 27));
            var mode = preferCloserTiles.GetValue(slate) ? TileFinderMode.Near : TileFinderMode.Random;

            // 大型要塞更容易被沼泽切断。首选干燥平原，次选小丘陵，最后放宽湿度与地势，始终排除水域和河流。
            float maxSwamp = prefab.size.x switch { >= 75 => 0.1f, >= 55 => 0.2f, _ => 0.3f };
            for (int pass = 0; pass < 3; pass++)
            {
                if (TileFinder.TryFindNewSiteTile(out PlanetTile tile, origin, range.min, range.max,
                    selectLandmarkChance: 0f, canSelectComboLandmarks: false, tileFinderMode: mode,
                    validator: candidate => Suitable(candidate, pass, maxSwamp)))
                {
                    slate.Set(storeAs.GetValue(slate), tile);
                    return true;
                }
            }
            return false;
        }

        private static bool Suitable(PlanetTile candidate, int pass, float maxSwamp)
        {
            if (Find.WorldGrid[candidate] is not SurfaceTile tile || tile.WaterCovered
                || tile.Rivers is { Count: > 0 } || tile.Landmark != null)
                return false;
            var hills = tile.HillinessForElevationGen;
            if (pass == 2)
                return hills != Hilliness.Impassable;
            if (pass == 1)
                return (hills == Hilliness.Flat || hills == Hilliness.SmallHills) && tile.swampiness <= 0.5f;
            return hills == Hilliness.Flat && tile.swampiness <= maxSwamp && !tile.IsCoastal;
        }
    }
}
