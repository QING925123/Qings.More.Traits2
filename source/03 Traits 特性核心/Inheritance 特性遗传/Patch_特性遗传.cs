using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>出生时按遗传父母选择定义和等级。每个婴儿单独创建实例，不转移来源和抑制标记。</summary>
    [HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome))]
    [QingPatchOwner("Trait")]
    internal static class Qing_TraitInheritance_Patch
    {
        private static void Postfix(Thing __result, Pawn geneticMother, Pawn father = null) =>
            ApplyToNewborn(__result, geneticMother, father);

        internal static void ApplyToNewborn(Thing result, Pawn geneticMother, Pawn father)
        {
            var settings = Qing_Mod.Settings;
            if (settings?.TraitInheritanceEnabled != true || result is not Pawn { Dead: false } baby ||
                baby.story?.traits?.allTraits == null) return;

            Inherit(baby, settings.TraitInheritanceFromMother ? geneticMother : null,
                settings.TraitInheritanceFromFather ? father : null,
                settings.TraitInheritanceSharedAlways, settings.TraitInheritanceCount);
        }

        private static Dictionary<TraitDef, int> Candidates(Pawn parent)
        {
            Dictionary<TraitDef, int> result = [];
            if (parent?.story?.traits?.allTraits is not { } traits) return result;
            foreach (var trait in traits)
            {
                // 基因由原版遗传。暂时被压制的特性也不作为当前的候选。
                if (trait?.def == null || trait.sourceGene != null || trait.Suppressed ||
                    TraitAvailability.IsInternal(trait.def) || TraitTransfer.Degree(trait.def, trait.Degree) == null) continue;
                result.TryAdd(trait.def, trait.Degree);
            }
            return result;
        }

        internal static void Inherit(Pawn baby, Pawn mother, Pawn father, bool sharedAlways, int count)
        {
            if (mother == null && father == null) return;
            var maternal = Candidates(mother);
            var paternal = Candidates(father);
            List<(TraitDef def, int degree)> pool = [];
            int sharedIndex = 0;
            foreach (var (def, degree) in maternal)
            {
                if (!paternal.Remove(def, out int otherDegree))
                {
                    pool.Add((def, degree));
                    continue;
                }
                // 父方同名项已移除，关闭必得时共有特性也只占一个候选位置。
                int selected = MPSafeRandom.Value(baby, "TraitInherit", sharedIndex++) < 0.5f ? degree : otherDegree;
                if (sharedAlways) TryInherit(baby, def, selected);
                else pool.Add((def, selected));
            }
            foreach (var (def, degree) in paternal) pool.Add((def, degree));

            // 只为成功添加的项扣名额。每次检查包括刚刚授予的特性，避免池内互斥。
            for (int i = 0; i < pool.Count && count > 0; i++)
            {
                int pick = MPSafeRandom.Range(i, pool.Count, baby, "TraitInheritPool", i);
                (pool[i], pool[pick]) = (pool[pick], pool[i]);
                if (TryInherit(baby, pool[i].def, pool[i].degree)) count--;
            }
        }

        private static bool TryInherit(Pawn baby, TraitDef def, int degree)
        {
            try
            {
                return TraitTransfer.TryGain(baby, def, degree) != null;
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"特性遗传失败 {def.defName} ({degree})：{ex}");
                return false;
            }
        }
    }

    /// <summary>
    /// 原版会深读 Trait 并重设 pawn，但旧版遗传留下的跨角色基因引用仍会被交叉解析。
    /// 在原版重建需求缓存之前断开外来引用，保留孩子已有的特性，不触发获得奖励。
    /// </summary>
    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.ExposeData))]
    [QingPatchOwner("Trait")]
    internal static class TraitOwnershipOnLoad
    {
        [HarmonyPrefix]
        private static void Prefix(TraitSet __instance, Pawn ___pawn)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit && ___pawn != null && __instance.allTraits != null)
                Repair(___pawn, __instance.allTraits);
        }

        internal static void Repair(Pawn owner, List<Trait> traits)
        {
            for (int i = 0; i < traits.Count; i++)
            {
                var t = traits[i];
                if (t?.def == null) continue;
                bool foreignSource = t.sourceGene?.pawn is { } source && source != owner;
                bool foreignSuppressor = t.suppressedByGene?.pawn is { } suppressor && suppressor != owner;
                if (t.pawn == owner && !foreignSource && !foreignSuppressor) continue;

                traits[i] = new Trait(t.def, t.Degree, t.ScenForced)
                {
                    pawn = owner,
                    sourceGene = foreignSource ? null : t.sourceGene,
                    suppressedByGene = foreignSuppressor ? null : t.suppressedByGene,
                    suppressedByTrait = t.suppressedByTrait
                };
            }
        }
    }
}
