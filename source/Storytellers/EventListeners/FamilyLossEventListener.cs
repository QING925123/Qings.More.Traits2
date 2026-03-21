using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 家庭成员失去事件监听器
    /// </summary>
    public class FamilyLossEventListener : SufferingEventListenerBase
    {
        public override string EventId => "FamilyLoss";
        public override SufferingRecordType EventType => SufferingRecordType.FamilyLoss;
        public override int BaseSufferingPoints => 30;

        protected override bool ShouldTrigger(SufferingEventContext context)
        {
            if (!base.ShouldTrigger(context))
            {
                return false;
            }

            if (context.Pawn == null || !context.Pawn.IsColonist || context.Pawn.Dead)
            {
                return false;
            }

            return true;
        }
    }
}
