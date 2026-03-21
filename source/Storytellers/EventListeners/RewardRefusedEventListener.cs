using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 拒绝奖励事件监听器
    /// </summary>
    public class RewardRefusedEventListener : SufferingEventListenerBase
    {
        public override string EventId => "RewardRefused";
        public override SufferingRecordType EventType => SufferingRecordType.RewardRefused;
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
