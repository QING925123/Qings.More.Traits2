#nullable enable
using RimWorld;
using System;
using Verse;

namespace QING_Traits.EventBus
{
    /// <summary>
    /// 集中维护跨系统方法预热清单。每次读档检查角色标识与肢体索引，方法准备只需成功执行一次。
    /// </summary>
    internal static class EventMethodWarmup
    {
        private static bool methodsPrepared;

        internal static void Run()
        {
            try
            {
                Qing_EventCacheManager.CheckThingId();
                Patches.MountLimbEfficiency.Warmup();
                if (methodsPrepared || !System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported) return;
                Prepare(typeof(TraitAddedEventHandler), nameof(TraitAddedEventHandler.HandleEvent));
                Prepare(typeof(TraitRemovedEventHandler), nameof(TraitRemovedEventHandler.HandleEvent));
                Prepare(typeof(Qing_EventBatchProcessor), nameof(Qing_EventBatchProcessor.AddEvent), "Drain",
                    nameof(Qing_EventBatchProcessor.ProcessSlice));
                Prepare(typeof(GameComponent_HediffExtension), "ProcessDirtyPawnAbilities", "EnsurePawnAbilities");
                Prepare(typeof(TraitEventRoutes), nameof(TraitEventRoutes.InvalidateIndexes));
                Prepare(typeof(RadiusGrid), "Collect", "Build", "Query");
                Prepare(typeof(ConditionCheckers.ConditionCheckerBase), "Check", "CheckAlreadyFiltered", "CheckInternal",
                    "TryGetCachedResult", "CacheResult", "BuildConfiguredKey");
                Prepare(typeof(ConditionCheckers.PawnNearbyLivingThingChecker), "DoCheck", "CollectNearby", "Eligible",
                    "MatchesTargetKind", "MatchesHostileFilter", "MatchesMode", "FinishCount");
                Prepare(typeof(ConditionCheckers.PawnSeaChecker), "DoCheck", "CheckMapHasSea", "CheckNearbySea", "ScanMap");
                Prepare(typeof(ConditionCheckers.PawnMountainChecker), "DoCheck", "CheckMapHasMountain", "CheckNearbyMountain", "ScanMap");
                Prepare(typeof(ConditionCheckers.PawnMechanitorChecker), "DoCheck", "CheckIsMechanitor", "CheckIsNotMechanitor");
                Prepare(typeof(ConditionCheckers.PawnLightChecker), "DoCheck", "ReadParameters");
                Prepare(typeof(ConditionCheckers.PawnSeasonChecker), "DoCheck", "GetCacheKey");
                Prepare(typeof(ConditionCheckers.PawnSpaceHabitatChecker), "DoCheck", "IsSpaceBiome");
                Prepare(typeof(ConditionCheckers.PawnWeatherChecker), "DoCheck");
                Prepare(typeof(ConditionCheckers.PawnApparelChecker), "DoCheck", "GetCacheKey");
                Prepare(typeof(ShieldRendererPatch), "DrawMap", "DrawSingle", "DrawMany", "Render", "TryPosition", "VisibleFor",
                    "ViewRect", "Eligible", "ShouldShowShieldBubble", "UpdateAnimationParameters");
                Prepare(typeof(Patches.MountLimbEfficiency), "Enter", "Prefix", "MultiplySegments", "SumDigits");
                Prepare(typeof(Qing_EventCacheManager), nameof(Qing_EventCacheManager.ShouldProcessQueued), "Admit");
                Prepare(typeof(GameComponent_HediffExtension), "CleanupHediffsBySourceTrait",
                    nameof(GameComponent_HediffExtension.RemoveTraitEffects), nameof(GameComponent_HediffExtension.RefreshSpawnedPawn));
                Prepare(typeof(TraitHediffUtility), nameof(TraitHediffUtility.SyncTraitAdded), nameof(TraitHediffUtility.OnTraitRemoved));
                Prepare(typeof(ConditionCheckers.GameComponent_ConditionChecker), "DoTick60");
                Prepare(typeof(GameComponent_QXFZManager), "DoTick");
                Prepare(typeof(GameComponent_YQ_元气管理器), "DoTick");

                // PrepareMethod 不递归准备被调方法。显式覆盖首次挂载、状态判定及组件初始化。
                Prepare(typeof(TraitHediffRuntimeInstance), "ApplyValidated", "AttachSource", "RememberOwned", "GetTargetBodyPart");
                Prepare(typeof(HediffMaker), nameof(HediffMaker.MakeHediff));
                Prepare(typeof(HediffSet), nameof(HediffSet.AddDirect), nameof(HediffSet.DirtyCache),
                    "CacheNeeds", "CacheMissingPartsCommonAncestors", "CacheThoughtsNullified");
                Prepare(typeof(HediffWithComps), "InitializeComps", "PostAdd", "PostRemoved");
                Prepare(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), nameof(Pawn_HealthTracker.RemoveHediff),
                    "CheckForStateChange", "ShouldBeDead", "ShouldBeDeadFromRequiredCapacity", "ShouldBeDowned",
                    nameof(Pawn_HealthTracker.Notify_Resurrected));
                Prepare(typeof(HediffComp_QING_EventCounter), "CompPostMake", "CompPostPostAdd", "InitializeCounter");
                Prepare(typeof(Qing_EventCounterCache), "Invalidate");
                Prepare(typeof(Hediffs.QING_HediffWithDynamicTrigger), "PostAdd", "get_CurStageIndex");
                Prepare(typeof(QING_HediffComp_DynamicTrigger), "CompPostPostAdd", "ValidateConfiguration", "PerformInitialCheck",
                    "EvaluateCondition", "EvaluateConditionChecker", "EvaluateSingleChecker", "EvaluateMultipleCheckers",
                    "EnsureCheckersInitialized", "CreateConfiguredChecker", "CreateCheckerContext", "CheckFilterConditions",
                    "CreateNearbyLivingThingChecker", "ParseTargetKinds", "ParseCheckMode", "ParseHostileMode",
                    "CreateLightChecker", "CreateTimeOfDayChecker", "CreateLocationChecker", "CreateDraftChecker",
                    "CreateJobChecker", "CreateSeasonChecker", "CreateWeatherChecker", "CreateApparelChecker",
                    "CreateMoodChecker", "CreateSpaceHabitatChecker", "CreateDietChecker");

                // 仅编译代码，不创建测试角色、调用复活或消耗随机数。读档仍逐次重建特性路由。
                Prepare(typeof(GameComponent_QINGCorpseRiseManager), "ContinueDue");
                Prepare(typeof(QING_TraitRewardExecutor), "DoCorpseRise", "DoCorpseRiseCore", "IsCorpseRiseModeAvailable",
                    "ResolveCorpseRiseFaction", "FindRandomHostileFaction");
                Prepare(typeof(ResurrectionUtility), nameof(ResurrectionUtility.TryResurrect));
                Prepare(typeof(PawnComponentsUtility), nameof(PawnComponentsUtility.CreateInitialComponents));
                Prepare(typeof(Pawn_NeedsTracker), nameof(Pawn_NeedsTracker.AddOrRemoveNeedsAsAppropriate));
                Prepare(typeof(PatchSystem.Kill.PatchManager_Kill_击杀管理.Pawn_Resurrected_Patch), "Postfix");
                Prepare(typeof(TraitWorkerDispatch), nameof(TraitWorkerDispatch.OnPawnResurrected), "DispatchToAllTraits");
                Prepare(typeof(EventSystem.Qing_EventTriggerCenter), "TryTrigger", "GetEventDef", "IsValidEventTarget");
                Prepare(typeof(PawnResurrectedEventHandler), nameof(PawnResurrectedEventHandler.HandleEvent));
                Prepare(typeof(EventSystem.PatchManager_EventTriggerNodes), "TriggerSingle", "TriggerNodesCore", "TriggerForPawn");
                if (ModsConfig.AnomalyActive)
                {
                    Prepare(typeof(MutantUtility), nameof(MutantUtility.CanResurrectAsShambler),
                        nameof(MutantUtility.ResurrectAsShambler), "RestoreBodyParts", "SetFreshPawnAsMutant");
                    Prepare(typeof(Hediff_Shambler), nameof(Hediff_Shambler.StartRising), "PostAdd");
                }
                methodsPrepared = true;
            }
            catch (Exception ex) { LogUtil.Warning("[QING] Optional JIT warmup: " + ex.Message); }
        }

        private static void Prepare(Type type, params ReadOnlySpan<string> names)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            foreach (var method in type.GetMethods(flags))
            {
                if (!names.Contains(method.Name) || method.ContainsGenericParameters || method.IsAbstract) continue;
                try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle); }
                catch (Exception ex) { LogUtil.Warning($"[QING] Optional JIT {type.Name}.{method.Name}: {ex.Message}"); }
            }
        }
    }
}
