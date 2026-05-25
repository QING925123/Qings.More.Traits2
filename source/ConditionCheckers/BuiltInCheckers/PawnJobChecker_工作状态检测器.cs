using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn工作状态检测器
    /// 检测Pawn当前的工作状态（是否有工作、是否被强制工作等）
    /// 对应 HediffComp_QING_DynamicTrigger 的 Job 相关触发条件
    ///
    /// 支持通过CheckerParameters配置参数：
    /// - requireJob: 是否检测有工作状态（true=有工作，false=无工作/闲置，默认true）
    /// - requirePlayerForced: 是否检测被玩家强制工作（true=强制工作，false=非强制，默认false）
    /// </summary>
    public class PawnJobChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 是否检测有工作状态
        /// true = 检测是否有工作（CurJob != null）
        /// false = 检测是否无工作/闲置（CurJob == null）
        /// </summary>
        public bool RequireJob { get; set; } = true;

        /// <summary>
        /// 是否检测被玩家强制工作
        /// true = 检测被强制工作（CurJob.playerForced && !Drafted）
        /// false = 不检测强制状态（只检测 CurJob 是否存在）
        /// </summary>
        public bool RequirePlayerForced { get; set; } = false;

        /// <summary>
        /// 静态构造函数：自动注册检测器到注册中心
        /// </summary>
        static PawnJobChecker()
        {
            ConditionCheckerRegistry.Register(new PawnJobChecker());
        }

        public override string CheckerId => "PawnJob";

        public override string Label => "工作状态检测";

        public override string Description => "检测Pawn当前是否有工作或是否被强制工作";

        public override CheckFrequency Frequency => CheckFrequency.EventDriven;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            var job = context.Pawn.CurJob;
            bool hasJob = job != null;

            if (!RequireJob)
            {
                if (hasJob)
                    return false;
                context.ResultDetail = "Pawn处于闲置状态";
                return true;
            }

            if (!hasJob)
                return false;

            if (RequirePlayerForced)
            {
                if (job.playerForced && !context.Pawn.Drafted)
                {
                    context.ResultDetail = "Pawn被玩家强制工作中";
                    return true;
                }
                return false;
            }

            context.ResultDetail = "Pawn有工作";
            return true;
        }
    }
}