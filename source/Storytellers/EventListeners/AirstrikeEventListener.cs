using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 空投事件监听器
    /// </summary>
    public class AirstrikeEventListener : SufferingEventListenerBase
    {
        public override string EventId => "Airstrike";
        public override SufferingRecordType EventType => SufferingRecordType.Airstrike;
        public override int BaseSufferingPoints => 50;

        protected override bool ShouldTrigger(SufferingEventContext context)
        {
            if (!base.ShouldTrigger(context))
            {
                return false;
            }

            return true;
        }
    }
}
