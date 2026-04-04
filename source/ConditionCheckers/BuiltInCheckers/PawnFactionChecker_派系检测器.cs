using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn派系检测器
    /// 检测Pawn是否属于指定派系
    /// </summary>
    public class PawnFactionChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum FactionCheckMode
        {
            /// <summary>
            /// 检测是否属于玩家派系
            /// </summary>
            PlayerFaction,

            /// <summary>
            /// 检测是否不属于玩家派系
            /// </summary>
            NotPlayerFaction,

            /// <summary>
            /// 检测是否属于指定派系
            /// </summary>
            SpecificFaction
        }

        /// <summary>
        /// 检测模式
        /// </summary>
        public FactionCheckMode Mode { get; set; } = FactionCheckMode.PlayerFaction;

        /// <summary>
        /// 指定派系的defName（仅 SpecificFaction 模式有效）
        /// </summary>
        public string RequiredFactionDefName { get; set; }

        public override string CheckerId => "PawnFaction";

        public override string Label => "派系检测";

        public override string Description => "检测Pawn是否属于指定派系";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            switch (Mode)
            {
                case FactionCheckMode.PlayerFaction:
                    if (context.Pawn.Faction == Faction.OfPlayer)
                    {
                        context.ResultDetail = "Pawn属于玩家派系";
                        return true;
                    }
                    return false;

                case FactionCheckMode.NotPlayerFaction:
                    if (context.Pawn.Faction != Faction.OfPlayer)
                    {
                        context.ResultDetail = "Pawn不属于玩家派系";
                        return true;
                    }
                    return false;

                case FactionCheckMode.SpecificFaction:
                    if (string.IsNullOrEmpty(RequiredFactionDefName))
                        return false;

                    FactionDef requiredFactionDef = DefDatabase<FactionDef>.GetNamedSilentFail(RequiredFactionDefName);
                    if (requiredFactionDef == null)
                        return false;

                    if (context.Pawn.Faction?.def == requiredFactionDef)
                    {
                        context.ResultDetail = $"Pawn属于派系: {context.Pawn.Faction.Name}";
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }
    }
}
