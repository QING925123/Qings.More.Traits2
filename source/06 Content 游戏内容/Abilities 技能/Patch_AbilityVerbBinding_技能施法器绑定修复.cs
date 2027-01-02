using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>
/// 旧档升级时，VerbTracker 在解析引用阶段按新类型重建施法器，早于此阶段的
/// Ability.Initialize 只绑定了原先的实例。再次保存后空引用也会留在档中。
/// 原版 Ability 和 QING_Ability 都使用该施法器，统一在引用解析完成后补绑。
/// </summary>
[HarmonyPatch(typeof(Ability), nameof(Ability.ExposeData))]
[QingPatchOwner("Content")]
internal static class Patch_AbilityVerbBinding
{
    [HarmonyPostfix]
    public static void Postfix(Ability __instance)
    {
        TraitAbilityUtility.ExposeGrant(__instance);
        if (Scribe.mode != LoadSaveMode.PostLoadInit ||
            __instance.def?.verbProperties?.verbClass != typeof(Verb_RecheckTraitAbility))
            return;

        // 只修复当前技能拥有的空引用。重新 Initialize 会重建组件并重置充能。
        var tracker = __instance.VerbTracker;
        if (ReferenceEquals(tracker.directOwner, __instance) &&
            tracker.PrimaryVerb is Verb_RecheckTraitAbility { ability: null } verb &&
            ReferenceEquals(verb.verbTracker, tracker))
            verb.ability = __instance;
    }
}
