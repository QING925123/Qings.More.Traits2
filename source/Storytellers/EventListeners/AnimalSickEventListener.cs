using RimWorld;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 养殖动物生病事件监听器
    /// </summary>
    public class AnimalSickEventListener : SufferingEventListenerBase
    {
        public override string EventId => "AnimalSick";
        public override SufferingRecordType EventType => SufferingRecordType.AnimalSick;
        public override int BaseSufferingPoints => 5;

        protected override bool ShouldTrigger(SufferingEventContext context)
        {
            if (!base.ShouldTrigger(context))
            {
                return false;
            }

            if (context.Pawn == null || context.Pawn.Dead)
            {
                return false;
            }

            if (!context.Pawn.RaceProps.Animal)
            {
                return false;
            }

            if (context.Pawn.Faction != Faction.OfPlayer)
            {
                return false;
            }

            if (!context.AdditionalData.TryGetValue("hediff", out object hediffObj) || !(hediffObj is Hediff hediff))
            {
                return false;
            }

            if (!IsDisease(hediff))
            {
                return false;
            }

            return true;
        }

        private bool IsDisease(Hediff hediff)
        {
            if (hediff == null || hediff.def == null)
            {
                return false;
            }

            if (hediff.def.injuryProps != null)
            {
                return false;
            }

            if (hediff.def.addedPartProps != null)
            {
                return false;
            }

            if (!hediff.def.isBad)
            {
                return false;
            }

            if (hediff.def.hediffClass != null &&
                (hediff.def.hediffClass.Name.Contains("Disease") ||
                 hediff.def.hediffClass.Name.Contains("Infection")))
            {
                return true;
            }

            string defName = hediff.def.defName.ToLower();
            string label = hediff.def.label?.ToLower() ?? "";

            string[] diseaseKeywords = new string[]
            {
                "flu", "plague", "malaria", "sleepingsickness", "gutworms",
                "muscleparasites", "fibrousmechanites", "sensorymechanites",
                "carcinoma", "woundinfection", "asthma", "dementia",
                "alzheimers", "blindness", "cataract", "hearingloss",
                "badback", "cirrhosis", "abasia", "foodpoisoning",
                "toxicbuildup", "cryptosleepsickness", "resurrectionsickness",
                "malnutrition", "frail", "chemicaldamage", "hangover",
                "disease", "infection", "sickness", "illness", "poison",
                "virus", "bacteria", "parasite", "fever"
            };

            foreach (string keyword in diseaseKeywords)
            {
                if (defName.Contains(keyword) || label.Contains(keyword))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
