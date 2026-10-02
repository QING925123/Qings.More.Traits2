using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn殖民者检测器
    /// 检测Pawn是否为殖民者
    /// </summary>
    public class PawnColonistChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum ColonistCheckMode
        {
            /// <summary>
            /// 检测是否为殖民者
            /// </summary>
            IsColonist,

            /// <summary>
            /// 检测是否不为殖民者
            /// </summary>
            IsNotColonist,

            /// <summary>
            /// 检测是否为囚犯
            /// </summary>
            IsPrisoner,

            /// <summary>
            /// 检测是否不为囚犯
            /// </summary>
            IsNotPrisoner
        }

        /// <summary>
        /// 检测模式
        /// </summary>
        public ColonistCheckMode Mode { get; set; } = ColonistCheckMode.IsColonist;

        public override string CheckerId => "PawnColonist";

        public override string Label => "殖民者检测";

        public override string Description => "检测Pawn是否为殖民者或囚犯";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            switch (Mode)
            {
                case ColonistCheckMode.IsColonist:
                    if (context.Pawn.IsColonist)
                    {
                        context.ResultDetail = "Pawn是殖民者";
                        return true;
                    }
                    return false;

                case ColonistCheckMode.IsNotColonist:
                    if (!context.Pawn.IsColonist)
                    {
                        context.ResultDetail = "Pawn不是殖民者";
                        return true;
                    }
                    return false;

                case ColonistCheckMode.IsPrisoner:
                    if (context.Pawn.IsPrisoner)
                    {
                        context.ResultDetail = "Pawn是囚犯";
                        return true;
                    }
                    return false;

                case ColonistCheckMode.IsNotPrisoner:
                    if (!context.Pawn.IsPrisoner)
                    {
                        context.ResultDetail = "Pawn不是囚犯";
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }
    }
}
