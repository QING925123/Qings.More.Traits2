using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 殖民者死亡事件监听器
    /// </summary>
    public class DeathEventListener : SufferingEventListenerBase
    {
        public override string EventId => "Death";
        public override SufferingRecordType EventType => SufferingRecordType.Death;
        public override int BaseSufferingPoints => 100;

        protected override bool ShouldTrigger(SufferingEventContext context)
        {
            if (!base.ShouldTrigger(context))
            {
                return false;
            }

            if (context.Pawn == null || !context.Pawn.IsColonist)
            {
                return false;
            }

            return true;
        }
    }
}
