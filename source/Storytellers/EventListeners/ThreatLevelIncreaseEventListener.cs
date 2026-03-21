using System.Collections.Generic;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 威胁升级事件监听器
    /// </summary>
    public class ThreatLevelIncreaseEventListener : SufferingEventListenerBase
    {
        public override string EventId => "ThreatLevelIncrease";
        public override SufferingRecordType EventType => SufferingRecordType.ThreatLevelIncrease;
        public override int BaseSufferingPoints => 100;

        protected override bool ShouldTrigger(SufferingEventContext context)
        {
            if (!base.ShouldTrigger(context))
            {
                return false;
            }

            return true;
        }

        protected override int CalculateActualPoints(SufferingEventContext context)
        {
            int points = base.CalculateActualPoints(context);

            if (context.AdditionalData.TryGetValue("oldLevel", out object oldLevelObj) && oldLevelObj is int oldLevel)
            {
                if (context.AdditionalData.TryGetValue("newLevel", out object newLevelObj) && newLevelObj is int newLevel)
                {
                    points = (newLevel - oldLevel) * 100;
                }
            }

            return points;
        }
    }
}
