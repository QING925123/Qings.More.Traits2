using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 机械集群事件监听器
    /// </summary>
    public class MechClusterEventListener : SufferingEventListenerBase
    {
        public override string EventId => "MechCluster";
        public override SufferingRecordType EventType => SufferingRecordType.MechCluster;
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
