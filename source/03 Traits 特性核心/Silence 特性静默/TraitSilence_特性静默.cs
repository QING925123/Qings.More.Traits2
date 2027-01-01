using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using QING_Traits.PatchSystem;
using QING_Traits.PatchSystem.Trait;

namespace QING_Traits;

internal static class TraitSilence
{
    [ThreadStatic] private static bool checkingOwnership;
    private static readonly Action<TraitSet> RecacheTraits =
        AccessTools.MethodDelegate<Action<TraitSet>>(AccessTools.Method(typeof(TraitSet), "RecacheTraits"));
    private static readonly Lazy<HashSet<HediffDef>> TraitHediffs = new(CollectTraitHediffs);

    internal static bool Owns(Def def) => string.Equals(def?.modContentPack?.PackageIdPlayerFacing,
        "qing.more.traits2", StringComparison.OrdinalIgnoreCase);

    internal static bool Covers(Pawn pawn) => pawn?.MapHeld is { } map &&
        MapComponent_SilenceField.ForMap(map)?.Covers(pawn.PositionHeld) == true;

    internal static bool Suppresses(Pawn pawn, TraitDef def) => !checkingOwnership && Owns(def) && Covers(pawn);

    internal static bool Suppresses(Hediff hediff)
    {
        var source = TraitHediffRuntimeInstance.FindTraitSource(hediff);
        if (source?.sourceTraitDef != null)
            return source.SilencedByField(hediff.pawn);
        return Owns(hediff.def) && Covers(hediff.pawn) && TraitHediffs.Value.Contains(hediff.def);
    }

    // 奖励和旧存档的效果可能没有来源组件。从特性 Def 追溯本模组状态。
    private static HashSet<HediffDef> CollectTraitHediffs()
    {
        var hediffs = new HashSet<HediffDef>();
        foreach (var trait in DefDatabase<TraitDef>.AllDefsListForReading)
        {
            if (!Owns(trait)) continue;
            if (trait.GetModExtension<TraitHediffExtension>()?.hediffApplications is { } applications)
                foreach (var application in applications)
                    Add(application?.hediffDef);
            if (trait.GetModExtension<TraitAbilityExtension>()?.abilities is { } abilities)
                foreach (var ability in abilities)
                    AddAbility(ability);
            if (trait.degreeDatas != null)
                foreach (var degree in trait.degreeDatas)
                    if (degree.abilities != null)
                        foreach (var ability in degree.abilities)
                            AddAbility(ability);
        }
        return hediffs;

        void AddAbility(AbilityDef ability)
        {
            if (ability?.modExtensions == null) return;
            foreach (var extension in ability.modExtensions)
                if (extension is QING_AbilityExtension_Hediff hediff)
                    Add(hediff.hediff);
        }

        void Add(HediffDef def)
        {
            if (!Owns(def) || !hediffs.Add(def) || def.comps == null) return;
            foreach (var comp in def.comps)
            {
                var rewards = comp switch
                {
                    HediffCompProperties_DamageTrigger damage => damage.rewards,
                    HediffCompProperties_DeathEffectManager death => death.rewards,
                    HediffCompProperties_QING_EventCounter counter => counter.rewards,
                    _ => null
                };
                AddRewards(rewards);
                if (comp is HediffCompProperties_QING_PeriodicEffect { effectConfigs: { } configs })
                    foreach (var config in configs)
                        AddRewards(config?.rewards);
                if (comp is HediffCompProperties_QING_LevelTrigger { triggers: { } triggers })
                    foreach (var trigger in triggers)
                        AddRewards(trigger?.rewards);
            }
        }

        void AddRewards(List<TraitRewardConfig> rewards)
        {
            if (rewards == null) return;
            foreach (var reward in rewards)
                Add(reward?.hediffDef);
        }
    }

    internal static bool BlocksAbility(Ability ability)
    {
        Pawn pawn = ability.pawn;
        if (pawn?.MapHeld == null || pawn.story?.traits?.allTraits == null || !Covers(pawn)) return false;
        bool fromSilencedTrait = false;
        foreach (Trait trait in pawn.story.traits.allTraits)
        {
            if (!Grants(trait, ability.def)) continue;
            if (Owns(trait.def))
                fromSilencedTrait = true;
            else if (!trait.Suppressed)
                return false;
        }
        return fromSilencedTrait && !TraitAbilityUtility.IsProvidedByActiveGenes(pawn, ability.def);
    }

    internal static bool Grants(Trait trait, AbilityDef ability) =>
        trait?.CurrentData.abilities?.Contains(ability) == true ||
        trait?.def.GetModExtension<TraitAbilityExtension>()?.abilities?.Contains(ability) == true;

    internal static void RefreshPawn(Pawn pawn)
    {
        if (pawn.Destroyed || pawn.Dead) return;
        RefreshHediffCaches(pawn);
        if (pawn.story?.traits is not { } traits) return;
        bool hasOwnTrait = false;
        foreach (var trait in traits.allTraits)
        {
            if (trait == null || !Owns(trait.def)) continue;
            hasOwnTrait = true;
            break;
        }
        if (!hasOwnTrait) return;

        RecacheTraits(traits);
        pawn.Notify_DisabledWorkTypesChanged();
        pawn.skills?.DirtyAptitudes();
        pawn.needs?.mood?.thoughts?.situational?.Notify_SituationalThoughtsDirty();
        pawn.Drawer.renderer.SetAllGraphicsDirty();
        pawn.Map?.attackTargetsCache.UpdateTarget(pawn);
        if (ModsConfig.RoyaltyActive)
            MeditationFocusTypeAvailabilityCache.ClearFor(pawn);
        PatchManager_Trait_特性管理.RefreshSuppressedTraitEffects(pawn);
        if (Current.ProgramState != ProgramState.Playing) return;
        GameComponent_TraitWorkerTicker.ReevaluateActiveStatus(pawn);
        var manager = GameComponent_HediffExtension.GetManager();
        if (manager == null) return;

        // 有些角色首次生成时已经在立场内，出圈后补登记其健康状态。
        if (!Covers(pawn))
            manager.CachePawn(pawn);
        using var refresh = GameComponent_HediffExtension.BeginFullCheckBatch();
        foreach (var trait in traits.allTraits)
        {
            if (trait == null || !Owns(trait.def)) continue;
            manager.RefreshSilencedSource(pawn, trait.def);
            GameComponent_HediffExtension.NotifyTraitChanged(pawn, trait.def, alreadyRegistered: false);
        }
    }

    internal static void RefreshHediffCaches(Pawn pawn)
    {
        pawn.health?.hediffSet?.DirtyCache();
        QING_HoverRegistry.Rebuild(pawn);
        QING_WaterStridingRegistry.Rebuild(pawn);
    }

    [HarmonyPatch(typeof(Trait), nameof(Trait.Suppressed), MethodType.Getter)]
    [QingPatchOwner("Trait")]
    internal static class TraitSuppressedPatch
    {
        private static void Postfix(Trait __instance, ref bool __result)
        {
            if (!__result)
                __result = Suppresses(__instance.pawn, __instance.def);
        }
    }

    // 原版增删方法使用 HasTrait 检验所有权。静默只改变生效状态。
    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class TraitMutationPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait));
            yield return AccessTools.Method(typeof(TraitSet), nameof(TraitSet.RemoveTrait));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var hasTrait = AccessTools.Method(typeof(TraitSet), nameof(TraitSet.HasTrait), [typeof(TraitDef)]);
            var hasEquivalent = AccessTools.Method(typeof(TraitSet), nameof(TraitSet.HasNonSuppressedTrait));
            var suppressed = AccessTools.PropertyGetter(typeof(Trait), nameof(Trait.Suppressed));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(hasTrait))
                    instruction.operand = AccessTools.Method(typeof(TraitMutationPatch), nameof(HasTraitOutsideField));
                else if (instruction.Calls(hasEquivalent))
                    instruction.operand = AccessTools.Method(typeof(TraitMutationPatch), nameof(HasEquivalentOutsideField));
                else if (instruction.Calls(suppressed))
                    instruction.operand = AccessTools.Method(typeof(TraitMutationPatch), nameof(IsSuppressedOutsideField));
                else
                {
                    yield return instruction;
                    continue;
                }
                instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                yield return instruction;
            }
        }

        private static bool HasTraitOutsideField(TraitSet traits, TraitDef def)
        {
            bool wasChecking = checkingOwnership;
            checkingOwnership = true;
            try { return traits.HasTrait(def); }
            finally { checkingOwnership = wasChecking; }
        }

        private static bool HasEquivalentOutsideField(TraitSet traits, Trait trait)
        {
            bool wasChecking = checkingOwnership;
            checkingOwnership = true;
            try { return traits.HasNonSuppressedTrait(trait); }
            finally { checkingOwnership = wasChecking; }
        }

        private static bool IsSuppressedOutsideField(Trait trait)
        {
            bool wasChecking = checkingOwnership;
            checkingOwnership = true;
            try { return trait.Suppressed; }
            finally { checkingOwnership = wasChecking; }
        }
    }

    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class AbilityCanCastPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.PropertyGetter(typeof(Ability), nameof(Ability.CanCast));
            yield return AccessTools.DeclaredPropertyGetter(typeof(QING_Ability), nameof(Ability.CanCast));
        }

        private static void Postfix(Ability __instance, ref AcceptanceReport __result)
        {
            if (BlocksAbility(__instance))
                __result = "QING_SilenceField_AbilityBlocked".Translate().ToString();
        }
    }

    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class AbilityActivatePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            Type[] local = [typeof(LocalTargetInfo), typeof(LocalTargetInfo)];
            yield return AccessTools.Method(typeof(Ability), nameof(Ability.Activate), local);
            yield return AccessTools.Method(typeof(Ability), nameof(Ability.Activate), [typeof(GlobalTargetInfo)]);
            yield return AccessTools.DeclaredMethod(typeof(QING_Ability), nameof(Ability.Activate), local);
        }

        private static bool Prefix(Ability __instance, ref bool __result)
        {
            if (!BlocksAbility(__instance)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class HediffStagePatch
    {
        private static readonly HediffStage SilentStage = new();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.PropertyGetter(typeof(Hediff), nameof(Hediff.CurStage));
            yield return AccessTools.DeclaredPropertyGetter(typeof(Hediff_QING_SeverityContinuous), nameof(Hediff.CurStage));
            yield return AccessTools.DeclaredPropertyGetter(typeof(Hediff_QING_Level), nameof(Hediff.CurStage));
            yield return AccessTools.DeclaredPropertyGetter(typeof(Hediff_Exploration), nameof(Hediff.CurStage));
        }

        private static void Postfix(Hediff __instance, ref HediffStage __result)
        {
            if (__result != null && Suppresses(__instance))
                __result = SilentStage;
        }
    }

    [HarmonyPatch]
    [QingPatchOwner("Trait")]
    internal static class HediffEffectsPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in new[]
            {
                nameof(Hediff.PostTick), nameof(Hediff.PostTickInterval), nameof(Hediff.Notify_PawnDied),
                nameof(Hediff.Notify_PawnKilled), nameof(Hediff.Notify_KilledPawn),
                nameof(Hediff.Notify_PawnPostApplyDamage), nameof(Hediff.Notify_PawnUsedVerb),
                nameof(Hediff.Notify_EntropyGained), nameof(Hediff.Notify_ImplantUsed)
            })
            {
                // 仅基类 PostTick 需要推进到期计时。子类自行声明的 PostTick 仍走通用拦截。
                if (name != nameof(Hediff.PostTick))
                    yield return AccessTools.DeclaredMethod(typeof(HediffWithComps), name);
                foreach (Type type in typeof(TraitSilence).Assembly.GetTypes())
                    if (type.IsSubclassOf(typeof(Hediff)) && AccessTools.DeclaredMethod(type, name) is { } method)
                        yield return method;
            }
        }

        private static bool Prefix(Hediff __instance) => !Suppresses(__instance);
    }

    // 在装配期区分目标，避免 Harmony 在每次健康状态更新前动态取原方法句柄。
    [HarmonyPatch(typeof(HediffWithComps), nameof(Hediff.PostTick))]
    [QingPatchOwner("Trait")]
    internal static class HediffWithCompsPostTickPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Hediff __instance)
        {
            if (!Suppresses(__instance)) return true;
            // 持续状态仍可自然到期，静默不会延长临时增益或减益。
            if (__instance.TryGetComp<HediffComp_Disappears>() is { } expiration)
            {
                float adjustment = 0f;
                expiration.CompPostTick(ref adjustment);
            }
            return false;
        }
    }
}
