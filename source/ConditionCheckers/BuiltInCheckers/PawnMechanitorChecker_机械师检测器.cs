using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 机械师检测模式
    /// </summary>
    public enum MechanitorCheckMode
    {
        /// <summary>
        /// 检测是否是机械师
        /// </summary>
        IsMechanitor,

        /// <summary>
        /// 检测是否不是机械师
        /// </summary>
        IsNotMechanitor,

        /// <summary>
        /// 检测是否拥有机械体
        /// </summary>
        HasMechs,

        /// <summary>
        /// 检测是否可以控制机械体
        /// </summary>
        CanControlMechs
    }

    /// <summary>
    /// 机械师检测器
    /// 检测角色是否是机械师（需要Biotech DLC）
    /// </summary>
    public class PawnMechanitorChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "PawnMechanitorChecker";

        /// <summary>
        /// 检测模式
        /// </summary>
        public MechanitorCheckMode Mode { get; set; } = MechanitorCheckMode.IsMechanitor;

        /// <summary>
        /// 是否需要Biotech DLC（如果DLC未激活则返回false）
        /// </summary>
        public bool RequireBiotech { get; set; } = true;

        /// <summary>
        /// 执行检测
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            // 检查Biotech DLC是否激活
            if (RequireBiotech && !ModsConfig.BiotechActive)
                return false;

            if (context.Pawn == null)
                return false;

            switch (Mode)
            {
                case MechanitorCheckMode.IsMechanitor:
                    return CheckIsMechanitor(context);

                case MechanitorCheckMode.IsNotMechanitor:
                    return CheckIsNotMechanitor(context);

                case MechanitorCheckMode.HasMechs:
                    return CheckHasMechs(context);

                case MechanitorCheckMode.CanControlMechs:
                    return CheckCanControlMechs(context);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 检测是否是机械师
        /// </summary>
        private bool CheckIsMechanitor(ConditionCheckContext context)
        {
            if (context.Pawn.mechanitor != null)
            {
                context.ResultDetail = "角色是机械师";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测是否不是机械师
        /// </summary>
        private bool CheckIsNotMechanitor(ConditionCheckContext context)
        {
            if (context.Pawn.mechanitor == null)
            {
                context.ResultDetail = "角色不是机械师";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测是否拥有机械体
        /// </summary>
        private bool CheckHasMechs(ConditionCheckContext context)
        {
            if (context.Pawn.mechanitor == null)
                return false;

            // 检查是否使用了带宽（表示有控制的机械体）
            if (context.Pawn.mechanitor.UsedBandwidth > 0)
            {
                context.ResultDetail = $"角色拥有控制的机械体（使用带宽: {context.Pawn.mechanitor.UsedBandwidth}）";
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测是否可以控制机械体
        /// </summary>
        private bool CheckCanControlMechs(ConditionCheckContext context)
        {
            if (context.Pawn.mechanitor == null)
                return false;

            // 检查是否有可用的控制带宽
            if (context.Pawn.mechanitor.TotalBandwidth > context.Pawn.mechanitor.UsedBandwidth)
            {
                float availableBandwidth = context.Pawn.mechanitor.TotalBandwidth - context.Pawn.mechanitor.UsedBandwidth;
                context.ResultDetail = $"角色可以控制更多机械体（可用带宽: {availableBandwidth}）";
                return true;
            }

            return false;
        }
    }
}
