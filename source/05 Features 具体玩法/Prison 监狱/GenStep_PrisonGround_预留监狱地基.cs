using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>仅在营救站点的岩石生成前运行。保留天然开阔地，缺地时压低局部岩脊。</summary>
    public class QING_GenStep_PrisonGround : GenStep
    {
        internal const string PadKey = "QING_PrisonFortress_Pad";
        public PrefabDef prefab = null!;
        public override int SeedPart => 183502746;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (map.TileInfo.WaterCovered || !MapGenerator.TryGetVar<MapGenFloatGrid>("Elevation", out var elevation))
                return;
            // 额外留出两格外围空地，避免城门直接贴山。原版岩石生成阈值为 0.7。
            int w = prefab.size.x + 4, h = prefab.size.z + 4;
            if (w + 16 > map.Size.x || h + 16 > map.Size.z) return;
            // 预选结果交给建筑阶段优先复核，水域与其他任务占地以最终地图为准。
            if (!MapGenUtility.TryGetClosestClearRectTo(out CellRect pad, new IntVec2(w, h), map.Center))
                pad = CellRect.CenteredOn(map.Center, w, h);
            foreach (CellRect reserved in MapGenerator.UsedRects)
                if (reserved.Overlaps(pad)) return;
            MapGenerator.SetVar(PadKey, pad.ContractedBy(2));
            foreach (IntVec3 c in pad)
                if (elevation[c] > 0.7f) elevation[c] = 0.65f;
        }
    }
}
