using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.BaseGen;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace QING_Traits
{
    public class QING_GenStep_PrisonFortress_SR : QING_GenStep_PrisonFortress
    {
        public override int SeedPart => 183502743;
        protected override int PrisonSize => 9;

        protected override IEnumerable<CellRect> Roofs(CellRect fort)
        {
            yield return new CellRect(fort.minX + 6, fort.minZ + 23, 8, 7);
            yield return new CellRect(fort.minX + 21, fort.minZ + 23, 8, 7);
            yield return new CellRect(fort.minX + 6, fort.minZ + 6, 8, 5);
            yield return new CellRect(fort.minX + 21, fort.minZ + 6, 8, 5);
        }
    }

    /// <summary>三档共用原版任务角色与守军生成流程。坐标从西南角起算，正门在南侧。</summary>
    public abstract class QING_GenStep_PrisonFortress : GenStep
    {
        public PrefabDef prefab = null!;
        public SitePartDef prisonerPart = null!;
        protected abstract int PrisonSize { get; }
        protected virtual CellRect GuardArea(CellRect fort) => fort.ContractedBy(1);
        protected abstract IEnumerable<CellRect> Roofs(CellRect fort);

        public override void Generate(Map map, GenStepParams parms)
        {
            SitePart guards = parms.sitePart;
            SitePart cell = guards.site.parts.FirstOrDefault(p => p.def == prisonerPart);
            if (cell?.things == null || !cell.things.Any || cell.things[0] is not Pawn prisoner)
            {
                LogUtil.Error($"[QING特性任务] {prefab.defName} 监狱缺少任务囚犯，无法生成营救目标。");
                return;
            }

            if (!TryFindSite(map, out CellRect fort))
            {
                // 极小地图或被其他任务建筑占满时只保全营救目标和驻军，禁止另起原版哨所。
                LogUtil.Warning($"[QING堡垒] {prefab.defName} tile={map.Tile} 地图={map.Size} 占用区={MapGenerator.UsedRects.Count}，无可达的完整地基，启用应急关押点。");
                new QING_GenStep_PrisonerCenter().Generate(map, new GenStepParams { sitePart = cell });
                if (prisoner.Spawned && MapGenerator.TryGetVar<CellRect>("RectOfInterest", out var emergency))
                    SpawnGuards(map, guards, emergency.ExpandedBy(8).ClipInsideMap(map), emergency, emergency.CenterCell);
                return;
            }

            Faction faction = guards.site.Faction;
            IntVec3 center = fort.CenterCell;
            CellRect prison = CellRect.CenteredOn(center, PrisonSize, PrisonSize);
            MapGenerator.UsedRects.Add(fort);
            MapGenerator.SetVar("RectOfInterest", prison);

            int leveled = PrepareGround(map, fort);
            // 原版 SpawnPrefab 先铺地板，再逐件检查。提前 CanSpawnPrefab 会在软地面上误拒整张蓝图。
            var buildings = new List<Thing>();
            PrefabUtility.SpawnPrefab(prefab, map, center, Rot4.North, faction, buildings);
            CheckBuildings(map, center, faction, buildings);
            foreach (Thing thing in buildings)
            {
                if (thing is Building_Bed bed && prison.Contains(bed.Position))
                    bed.ForPrisoners = true;
                if (thing.TryGetComp<CompPowerPlant>() != null && thing.TryGetComp<CompRefuelable>() is { } fuel)
                    fuel.Refuel(fuel.Props.fuelCapacity);
            }

            // 只给室内区域加屋顶，庭院、火力阵地及大门露天。
            foreach (CellRect room in Roofs(fort).Prepend(prison))
            {
                foreach (IntVec3 c in room)
                    map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
            }
            map.powerNetManager.UpdatePowerNetsAndConnections_First();

            // 保留任务生成时已强化的 Pawn 和信号绑定。只从庭院解雾。
            cell.things.Take(prisoner);
            GenSpawn.Spawn(prisoner, center, map);
            prisoner.mindState.WillJoinColonyIfRescued = true;
            IntVec3 yard = center + IntVec3.South * (PrisonSize / 2 + 2);
            MapGenerator.rootsToUnfog.Add(yard);
            int count = SpawnGuards(map, guards, GuardArea(fort), prison, yard);
            Log.Message($"[QING堡垒] {prefab.defName} tile={map.Tile} 区域={fort} 整地={leveled} 建筑={buildings.Count(t => t.Spawned && t is Building)} 守军={count} 点数={guards.parms.threatPoints:0} 囚犯={prisoner.Position}");
        }

        private bool TryFindSite(Map map, out CellRect fort)
        {
            fort = CellRect.Empty;
            int width = map.Size.x, height = map.Size.z;
            int w = prefab.size.x, h = prefab.size.z;
            if (!MapGenerator.TryGetVar<CellRect>(QING_GenStep_PrisonGround.PadKey, out var preferred))
                preferred = CellRect.CenteredOn(map.Center, w, h);

            // 硬障碍不可覆盖；天然薄山岩、浅滩和软地按整地成本排序，不再一票否决。
            int forbidden = w * h * 8 + 1;
            var costs = new long[width + 1, height + 1];
            for (int z = 0; z < height; z++)
            {
                long row = 0;
                for (int x = 0; x < width; x++)
                {
                    var c = new IntVec3(x, 0, z);
                    var roof = map.roofGrid.RoofAt(c);
                    var edifice = c.GetEdifice(map);
                    var terrain = c.GetTerrain(map);
                    if ((roof != null && roof != RoofDefOf.RoofRockThin)
                        || (edifice != null && (edifice is not Mineable || edifice.Faction != null || !edifice.def.destroyable))
                        || c.GetFirstPawn(map) != null || terrain.passability == Traversability.Impassable)
                        row += forbidden;
                    else if (terrain.IsWater) row += 8;
                    else if (edifice != null || roof != null) row += 4;
                    else if (!c.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy)) row++;
                    costs[x + 1, z + 1] = costs[x + 1, z] + row;
                }
            }

            var candidates = new List<(CellRect rect, long score)>();
            for (int z = 8; z + h <= height - 8; z++)
            for (int x = 8; x + w <= width - 8; x++)
            {
                long cost = costs[x + w, z + h] - costs[x, z + h] - costs[x + w, z] + costs[x, z];
                if (cost >= forbidden) continue;
                var rect = new CellRect(x, z, w, h);
                candidates.Add((rect, cost * 16 + rect.CenterCell.DistanceToSquared(preferred.CenterCell)));
            }

            foreach (var candidate in candidates.OrderBy(c => c.score))
            {
                CellRect rect = candidate.rect;
                if (MapGenerator.UsedRects.Any(r => r.Overlaps(rect))) continue;
                var approach = new IntVec3(rect.CenterCell.x, 0, rect.minZ - 1);
                if (!approach.Standable(map) || !map.reachability.CanReachMapEdge(approach, TraverseParms.For(TraverseMode.PassDoors)))
                    continue;
                fort = rect;
                return true;
            }
            return false;
        }

        private static int PrepareGround(Map map, CellRect fort)
        {
            int leveled = 0;
            foreach (IntVec3 c in fort)
            {
                if (map.roofGrid.RoofAt(c) == RoofDefOf.RoofRockThin)
                    map.roofGrid.SetRoof(c, null);
                if (c.GetEdifice(map) is Mineable rock)
                    rock.Destroy(DestroyMode.Vanish);
                c.GetPlant(map)?.Destroy();
                if (c.GetTerrain(map).IsWater || !c.SupportsStructureType(map, TerrainAffordanceDefOf.Heavy))
                {
                    map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
                    leveled++;
                }
            }
            return leveled;
        }

        // 三张固定蓝图没有概率建筑。逐格核对并只补放不会覆盖其他建筑的缺件。
        private void CheckBuildings(Map map, IntVec3 center, Faction faction, List<Thing> spawned)
        {
            int repaired = 0, missing = 0;
            string first = null;
            foreach (var (data, pos, rot) in PrefabUtility.GetThings(prefab, center, Rot4.North))
            {
                if (data.def.category != ThingCategory.Building || pos.GetThingList(map).Any(t => t.def == data.def))
                    continue;
                var footprint = GenAdj.OccupiedRect(pos, rot, data.def.Size);
                if (!footprint.InBounds(map) || footprint.Any(c => c.GetFirstPawn(map) != null ||
                    c.GetThingList(map).Any(t => GenSpawn.SpawningWipes(data.def, t.def))))
                {
                    first ??= $"{data.def.defName}@{pos}";
                    missing++;
                    continue;
                }
                Thing thing = ThingMaker.MakeThing(data.def, data.stuff);
                if (thing.def.CanHaveFaction) thing.SetFaction(faction);
                if (GenSpawn.Spawn(thing, pos, map, rot) != null)
                {
                    spawned.Add(thing);
                    repaired++;
                }
                else
                {
                    first ??= $"{data.def.defName}@{pos}";
                    missing++;
                }
            }
            if (repaired + missing != 0)
                LogUtil.Warning($"[QING堡垒] {prefab.defName} 补放={repaired} 未放置={missing} 首个冲突={first}");
        }

        private static int SpawnGuards(Map map, SitePart part, CellRect guardArea, CellRect prison, IntVec3 yard)
        {
            Faction faction = part.site.Faction;
            float points = part.parms.threatPoints;
            var loadout = QING_SiteBudgetUtility.ResolveLoadout(points);
            // 使用原版哨所预报人数时的同一兵种、分数和种子。只配装本批守卫。
            int count = 0;
            var rp = new ResolveParams
            {
                rect = guardArea,
                faction = faction,
                singlePawnLord = LordMaker.MakeNewLord(faction, new LordJob_DefendBase(faction, yard, 25000, false), map),
                pawnGroupKindDef = PawnGroupKindDefOf.Settlement,
                pawnGroupMakerParams = new PawnGroupMakerParms
                {
                    tile = map.Tile, faction = faction, inhabitants = true,
                    points = points, seed = OutpostSitePartUtility.GetPawnGroupMakerSeed(part.parms)
                },
                singlePawnSpawnCellExtraPredicate = c => !prison.Contains(c) && c.GetEdifice(map) == null
                    && c.GetFirstThing<Building_Trap>(map) == null && c.GetFirstPawn(map) == null,
                postThingSpawn = thing =>
                {
                    if (thing is not Pawn pawn) return;
                    count++;
                    if (loadout != null && pawn.RaceProps.Humanlike)
                        QING_EliteEquipmentUtility.GiveEliteEquipment(pawn, loadout);
                }
            };
            BaseGen.globalSettings.map = map;
            BaseGen.symbolStack.Push("pawnGroup", rp);
            BaseGen.Generate();
            return count;
        }
    }
}
