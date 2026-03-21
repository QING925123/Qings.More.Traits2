using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 殖民者受伤事件监听器
    /// </summary>
    public class InjuryEventListener : SufferingEventListenerBase
    {
        public override string EventId => "Injury";
        public override SufferingRecordType EventType => SufferingRecordType.Injury;
        public override int BaseSufferingPoints => 1;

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
