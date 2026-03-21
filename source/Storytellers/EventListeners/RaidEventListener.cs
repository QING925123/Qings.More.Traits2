using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 殖民地袭击事件监听器
    /// </summary>
    public class RaidEventListener : SufferingEventListenerBase
    {
        public override string EventId => "Raid";
        public override SufferingRecordType EventType => SufferingRecordType.Raid;
        public override int BaseSufferingPoints => 30;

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
