using System.Collections.Generic;
using QING_Traits.ConditionCheckers;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>猫奴的三档陪伴心情。一个思绪只返回一个阶段，羁绊猫优先，其次是己方猫和绮罗种。</summary>
public sealed class ThoughtWorker_MN_Company : ThoughtWorker
{
    // 首次结算时所有模组的 Def 已加载。仅随工作器保存种族配置，不缓存角色、地图或关系。
    private readonly HashSet<ThingDef> cats = [];
    private PawnAnimalBondChecker? bond;

    internal static bool IsCat(ThingDef species)
    {
        if (species.race is not { Animal: true } race) return false;
        // 自定义叫声的猫可按种族精确补录。避免按译名或 Cat 子串误收人形种族和大型猛兽。
        if (species.defName is "Cat" or "AA_PhoenixOwlcat" or "Archocat") return true;
        if (race.baseBodySize > 0.5f || race.lifeStageAges == null) return false;
        foreach (var stage in race.lifeStageAges)
            if (stage.soundCall?.defName == "Pawn_Cat_Call") return true;
        return false;
    }

    private void ConfigureCats()
    {
        List<string> names = [];
        foreach (var species in DefDatabase<ThingDef>.AllDefsListForReading)
            if (IsCat(species) && cats.Add(species)) names.Add(species.defName);

        // 空名单不能传给检测器，否则省略种族限制会把任意羁绊动物算成猫。
        if (names.Count == 0) return;
        bond = new PawnAnimalBondChecker(new RuleArgs("PawnAnimalBond",
        [
            new() { key = "sameMap", value = "true" },
            new() { key = "raceDef", value = string.Join(",", names) }
        ], false));
    }

    private bool configured;

    protected override ThoughtState CurrentStateInternal(Pawn pawn)
    {
        if (pawn.Map == null || pawn.Faction == null) return ThoughtState.Inactive;
        if (!configured)
        {
            ConfigureCats();
            configured = true;
        }
        if (bond != null && bond.Check(new ConditionCheckContext(pawn)))
            return ThoughtState.ActiveAtStage(2);

        bool kiiro = false;
        foreach (var other in pawn.Map.mapPawns.SpawnedPawnsInFaction(pawn.Faction))
        {
            if (other == pawn || other.Dead) continue;
            if (cats.Contains(other.def)) return ThoughtState.ActiveAtStage(0);
            if (other.def.defName == "Kiiro_Race") kiiro = true;
        }
        return kiiro ? ThoughtState.ActiveAtStage(1) : ThoughtState.Inactive;
    }
}

/// <summary>猫奴看绮罗种。特性由思绪的 requiredTraits 检查，可选种族只匹配名称。</summary>
public sealed class ThoughtWorker_MN_BigCat : ThoughtWorker
{
    protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn other) =>
        other != pawn && other?.def.defName == "Kiiro_Race" && RelationsUtility.PawnsKnowEachOther(pawn, other)
            ? ThoughtState.ActiveDefault : ThoughtState.Inactive;
}

/// <summary>绮罗种看猫奴。反向思绪需独立结算，两位绮罗种都持有特性时两个方向均可生效。</summary>
public sealed class ThoughtWorker_MN_Ears : ThoughtWorker
{
    protected override ThoughtState CurrentSocialStateInternal(Pawn pawn, Pawn other) =>
        pawn.def.defName == "Kiiro_Race" && other != pawn && QING_TraitCache.HasTrait(other, "QING_MN")
            && RelationsUtility.PawnsKnowEachOther(pawn, other)
            ? ThoughtState.ActiveDefault : ThoughtState.Inactive;
}
