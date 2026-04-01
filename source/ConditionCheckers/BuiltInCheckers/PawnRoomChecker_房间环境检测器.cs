using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn房间环境检测器
    /// 检测Pawn所在房间的属性（印象、温度、光照等）
    /// </summary>
    public class PawnRoomChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 目标房间属性定义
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

        public override string CheckerId => "PawnRoom_" + (TargetRoomStatDef?.defName ?? "Unknown");

        public override string Label => $"房间检测: {TargetRoomStatDef?.label ?? "未知"}";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (TargetRoomStatDef == null || context.Pawn == null)
                return false;

            Room room = context.Pawn.GetRoom();

            // 检查是否在室内
            if (RequireIndoors && (room == null || room.PsychologicallyOutdoors))
                return false;

            if (room == null)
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
    }
}
