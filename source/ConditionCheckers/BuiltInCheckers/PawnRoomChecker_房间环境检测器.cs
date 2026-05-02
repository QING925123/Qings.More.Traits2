using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn房间环境检测器
    /// 检测Pawn所在房间的属性（印象、温度、光照、潮湿等）
    /// </summary>
    public class PawnRoomChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public RoomCheckMode CheckMode { get; set; } = RoomCheckMode.RoomStat;

        /// <summary>
        /// 目标房间属性定义（仅在RoomStat模式下使用）
        /// </summary>
        public RoomStatDef TargetRoomStatDef { get; set; }

        /// <summary>
        /// 最小属性值
        /// </summary>
        public float MinValue { get; set; } = float.MinValue;

        /// <summary>
        /// 最大属性值
        /// </summary>
        public float MaxValue { get; set; } = float.MaxValue;

        /// <summary>
        /// 是否检测低于最小值
        /// </summary>
        public bool CheckBelowMin { get; set; } = false;

        /// <summary>
        /// 是否要求必须在室内
        /// </summary>
        public bool RequireIndoors { get; set; } = true;

        /// <summary>
        /// 最小平均光照（仅在Lighting模式下使用，默认0.5）
        /// </summary>
        public float MinAverageLighting { get; set; } = 0.5f;

        public override string CheckerId => "PawnRoom_" + CheckMode.ToString() + (TargetRoomStatDef?.defName ?? "");

        public override string Label => $"房间检测: {CheckMode}";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            Room room = context.Pawn.GetRoom();

            // 检查是否在室内
            if (RequireIndoors && (room == null || room.PsychologicallyOutdoors))
                return false;

            if (room == null)
                return false;

            return CheckMode switch
            {
                RoomCheckMode.RoomStat => CheckRoomStat(context, room),
                RoomCheckMode.DampCell => CheckDampCell(context, room),
                RoomCheckMode.Lighting => CheckLighting(context, room),
                _ => false
            };
        }

        /// <summary>
        /// 检测房间属性（原有逻辑）
        /// </summary>
        private bool CheckRoomStat(ConditionCheckContext context, Room room)
        {
            if (TargetRoomStatDef == null)
                return false;

            float statValue = room.GetStat(TargetRoomStatDef);

            if (CheckBelowMin)
            {
                // 检测低于最小值
                if (statValue < MinValue)
                {
                    context.ResultDetail = $"Room: {room.Role?.label ?? "未知"}, {TargetRoomStatDef.label}: {statValue:F1} < {MinValue:F1}";
                    return true;
                }
                return false;
            }

            // 检测在范围内
            if (statValue >= MinValue && statValue <= MaxValue)
            {
                context.ResultDetail = $"Room: {room.Role?.label ?? "未知"}, {TargetRoomStatDef.label}: {statValue:F1}";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测潮湿牢房（房间内是否有水或土壤地形）
        /// 学习自Geneva Checklist的CrimeChecker_DampCell
        /// </summary>
        private bool CheckDampCell(ConditionCheckContext context, Room room)
        {
            Map map = room.Map;
            if (map == null)
                return false;

            // 检查房间内所有格子的地形
            bool isDamp = room.Cells.Select(cell => map.terrainGrid.TerrainAt(cell))
                .Any(terrain => terrain != null && (terrain.IsWater || terrain.IsSoil));

            if (isDamp)
            {
                context.ResultDetail = $"潮湿房间: {room.Role?.label ?? "未知"} - 检测到水或土壤地形";
                return true;
            }

            context.ResultDetail = $"房间: {room.Role?.label ?? "未知"} - 干燥";
            return false;
        }

        /// <summary>
        /// 检测房间平均光照
        /// 学习自Geneva Checklist的CrimeChecker_PrisonLighting
        /// </summary>
        private bool CheckLighting(ConditionCheckContext context, Room room)
        {
            Map map = room.Map;
            if (map == null)
                return false;

            // 计算房间内所有格子的平均光照
            float averageLighting = 0f;
            int cellCount = 0;

            foreach (IntVec3 cell in room.Cells)
            {
                if (!cell.InBounds(map))
                    continue;

                // 简化光照计算，使用地图的光照信息
                averageLighting += cell.Roofed(map) ? 0.3f : 0.8f;
                cellCount++;
            }

            if (cellCount > 0)
            {
                averageLighting /= cellCount;
            }

            if (averageLighting < MinAverageLighting)
            {
                context.ResultDetail = $"房间光照不足: {room.Role?.label ?? "未知"}, 平均光照: {averageLighting:F2} < 阈值: {MinAverageLighting:F2}";
                return true;
            }

            context.ResultDetail = $"房间光照充足: {room.Role?.label ?? "未知"}, 平均光照: {averageLighting:F2}";
            return false;
        }
    }

    /// <summary>
    /// 房间检测模式
    /// </summary>
    public enum RoomCheckMode
    {
        /// <summary>
        /// 房间属性检测（原有逻辑）
        /// </summary>
        RoomStat,

        /// <summary>
        /// 潮湿牢房检测
        /// </summary>
        DampCell,

        /// <summary>
        /// 光照检测
        /// </summary>
        Lighting
    }
}
