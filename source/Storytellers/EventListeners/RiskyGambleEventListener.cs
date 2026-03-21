using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 风险赌注失败事件监听器
    /// 选择风险的赌注获得诅咒时触发
    /// </summary>
    public class RiskyGambleEventListener : SufferingEventListenerBase
    {
        public override string EventId => "RiskyGamble";
        public override SufferingRecordType EventType => SufferingRecordType.RiskyGamble;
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
