using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    public class HediffCompProperties_DamageTrigger : HediffCompProperties
    {
        public HediffCompProperties_DamageTrigger()
        {
            this.compClass = typeof(HediffComp_DamageTrigger);
        }

        public float minDamageThreshold = 5f;

        public float maxDamageThreshold = 0f;

        public List<DamageDef> allowedDamageTypes;

        public List<DamageDef> blockedDamageTypes;

        public int maxTriggerCount = 0;

        public int cooldownTicks = 0;

        public List<HediffToAddConfig> hediffsToAdd;

        public List<HediffDef> hediffsToRemove;

        public List<AbilityDef> abilitiesToGive;

        public SoundDef soundOnTrigger;

        public HediffDef durationBonusHediff;

        public float durationBonusPerSeverity = 0f;
    }
}
