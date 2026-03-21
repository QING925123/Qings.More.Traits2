using RimWorld;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 养殖动物死亡事件监听器
    /// </summary>
    public class AnimalDeathEventListener : SufferingEventListenerBase
    {
        public override string EventId => "AnimalDeath";
        public override SufferingRecordType EventType => SufferingRecordType.AnimalDeath;
        public override int BaseSufferingPoints => 8;

        protected override bool ShouldTrigger(SufferingEventContext context)
        {
            if (!base.ShouldTrigger(context))
            {
                return false;
            }

            if (context.Pawn == null || !context.Pawn.RaceProps.Animal)
            {
                return false;
            }

            if (context.Pawn.Faction != Faction.OfPlayer)
            {
                return false;
            }

            return true;
        }
    }
}
