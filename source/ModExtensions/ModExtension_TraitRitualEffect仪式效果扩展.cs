using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;

namespace QING_Traits
{
    public class TraitRitualEffectExtension : TraitRewardEffectExtensionBase
    {
        public bool enableRitualEffects = true;
        public bool requireOrganizerOnly = false;
        public List<RitualEffectConfig> ritualEffects = [];

        public override bool HasValidConfigs => enableRitualEffects && ritualEffects != null && ritualEffects.Any(c => c.IsValid);
    }

    public class RitualEffectConfig : TraitRewardEffectConfigBase
    {
        public List<string> applicableRituals;
        public float minQuality = -1f;
        public int cooldownTicks = -1;
        public bool requireOrganizer = false;
        public string letterRelatedDef;

        public bool MatchesRitual(string ritualDefName)
        {
            if (applicableRituals == null || applicableRituals.Count == 0)
                return true;

            return applicableRituals.Contains(ritualDefName);
        }

        public override int GetEffectiveCooldown(int fallbackGlobalCooldown)
        {
            return cooldownTicks > 0 ? cooldownTicks : fallbackGlobalCooldown;
        }
    }
}