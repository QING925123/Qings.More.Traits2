using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;

namespace QING_Traits
{
    public enum TitleChangeType
    {
        Promotion,
        Demotion
    }

    public class TraitTitleEffectExtension : TraitRewardEffectExtensionBase
    {
        public bool enableTitleEffects = true;
        public List<TitleEffectConfig> titleEffects = [];

        public override bool HasValidConfigs => enableTitleEffects && titleEffects != null && titleEffects.Any(c => c.IsValid);
    }

    public class TitleEffectConfig : TraitRewardEffectConfigBase
    {
        public TitleChangeType triggerOn = TitleChangeType.Promotion;
        public int cooldownTicks = -1;

        public override int GetEffectiveCooldown(int fallbackGlobalCooldown)
        {
            return cooldownTicks > 0 ? cooldownTicks : fallbackGlobalCooldown;
        }
    }

    public class TitleEffectCooldownEntry : TraitEffectCooldownEntry { }
}