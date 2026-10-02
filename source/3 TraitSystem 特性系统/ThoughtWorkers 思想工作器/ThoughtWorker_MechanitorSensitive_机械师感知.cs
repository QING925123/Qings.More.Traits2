using QING_Traits.Utilities;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 心情Worker：检测角色是否是机械师并产生相应的心情效果
    /// </summary>
    public class ThoughtWorker_MechanitorSensitive : ThoughtWorker
    {
        /// <summary>
        /// 检查当前状态，判断是否应该触发心情
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 需要Biotech激活
            if (!ModDetectionUtility.IsBiotechActive)
            {
                return ThoughtState.Inactive;
            }

            // 使用条件检测器框架检测是否是机械师
            var context = new ConditionCheckContext(p);
            var checker = new PawnMechanitorChecker
            {
                Mode = MechanitorCheckMode.IsMechanitor
            };
            if (checker.Check(context))
            {
                return ThoughtState.ActiveDefault;
            }

            return ThoughtState.Inactive;
        }
    }
}