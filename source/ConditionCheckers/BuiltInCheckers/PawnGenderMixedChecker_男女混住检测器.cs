using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 男女混住检测器
    /// 检测房间内是否同时有男性和女性角色
    /// 学习自Geneva Checklist的思路
    /// </summary>
    public class PawnGenderMixedChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 是否要求必须在室内
        /// </summary>
        public bool RequireIndoors { get; set; } = true;

        /// <summary>
        /// 检查房间角色类型：是否包含殖民者/囚犯/奴隶等
        /// </summary>
        public List<PawnKindCheckMode> CheckPawnKinds { get; set; } = new()
        {
            PawnKindCheckMode.Colonist,
            PawnKindCheckMode.Prisoner
        };

        public override string CheckerId => "PawnGenderMixed";

        public override string Label => "男女混住检测";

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

            Map map = room.Map;
            if (map == null)
                return false;

            // 收集房间内的所有符合条件的角色
            var roomPawns = new List<Pawn>();

            foreach (IntVec3 cell in room.Cells)
            {
                if (!cell.InBounds(map))
                    continue;

                List<Thing> things = cell.GetThingList(map);
                foreach (Thing thing in things)
                {
                    Pawn pawn = thing as Pawn;
                    if (pawn == null || pawn.Dead || pawn.Destroyed)
                        continue;

                    // 检查角色类型
                    if (IsPawnKindAllowed(pawn))
                    {
                        if (!roomPawns.Contains(pawn))
                        {
                            roomPawns.Add(pawn);
                        }
                    }
                }
            }

            // 检查是否同时有男性和女性
            bool hasMale = roomPawns.Any(p => p.gender == Gender.Male);
            bool hasFemale = roomPawns.Any(p => p.gender == Gender.Female);

            if (hasMale && hasFemale)
            {
                int maleCount = roomPawns.Count(p => p.gender == Gender.Male);
                int femaleCount = roomPawns.Count(p => p.gender == Gender.Female);
                context.ResultDetail = $"男女混住: {room.Role?.label ?? "未知房间"} - 男:{maleCount}, 女:{femaleCount}";
                return true;
            }

            context.ResultDetail = $"房间: {room.Role?.label ?? "未知房间"} - 单一性别";
            return false;
        }

        /// <summary>
        /// 检查角色类型是否符合要求
        /// </summary>
        private bool IsPawnKindAllowed(Pawn pawn)
        {
            foreach (PawnKindCheckMode mode in CheckPawnKinds)
            {
                if (mode == PawnKindCheckMode.Colonist && pawn.IsColonist)
                    return true;
                if (mode == PawnKindCheckMode.Prisoner && pawn.IsPrisoner)
                    return true;
                if (mode == PawnKindCheckMode.Slave && pawn.IsSlave)
                    return true;
                if (mode == PawnKindCheckMode.Guest && !pawn.IsColonist && !pawn.IsPrisoner && !pawn.IsSlave && pawn.Faction != Faction.OfPlayer)
                    return true;
                if (mode == PawnKindCheckMode.Any)
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 角色类型检查模式
    /// </summary>
    public enum PawnKindCheckMode
    {
        /// <summary>
        /// 殖民者
        /// </summary>
        Colonist,

        /// <summary>
        /// 囚犯
        /// </summary>
        Prisoner,

        /// <summary>
        /// 奴隶
        /// </summary>
        Slave,

        /// <summary>
        /// 访客
        /// </summary>
        Guest,

        /// <summary>
        /// 任何类型
        /// </summary>
        Any
    }
}
