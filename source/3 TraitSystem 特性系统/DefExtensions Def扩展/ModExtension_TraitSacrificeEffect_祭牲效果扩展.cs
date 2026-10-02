using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits
{
    public class TraitSacrificeEffectExtension : TraitRewardEffectExtensionBase
    {
        public bool enableSacrificeEffects = true;
        public List<SacrificeEffectConfig> sacrificeEffects = [];

        public override bool HasValidConfigs => enableSacrificeEffects && sacrificeEffects != null && sacrificeEffects.Any(c => c.IsValid);
    }

    public class SacrificeEffectConfig : TraitRewardEffectConfigBase { }
}