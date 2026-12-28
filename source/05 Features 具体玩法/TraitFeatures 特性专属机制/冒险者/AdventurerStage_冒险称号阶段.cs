using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>每阶属性是完整快照。普通技能向后继承，限定技能只归本阶。</summary>
public sealed class AdventurerStage : HediffStage
{
    public string rankId;
    [MustTranslate] public string description;
    public int requiredQuests;
    public List<AbilityDef> abilities;
    public List<AbilityDef> rankOnlyAbilities;
    [Unsaved] internal int threshold;
    [Unsaved] internal readonly List<AbilityDef> unlocked = [];
}
