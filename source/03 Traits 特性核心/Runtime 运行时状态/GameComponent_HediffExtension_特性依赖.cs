#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

public partial class GameComponent_HediffExtension
{
    // 依赖跟随事件桶注册/移除，读档时从已解析的配置重建，不写入存档。
    private readonly Dictionary<string, HashSet<TraitHediffRuntimeInstance>> colonyDependents = new(StringComparer.Ordinal);
    private readonly HashSet<TraitHediffRuntimeInstance> unknownDependencies = [];
    private readonly HashSet<TraitHediffRuntimeInstance> queuedChecks = [];
    private readonly Queue<TraitHediffRuntimeInstance> checkQueue = new();
    private bool flushingChecks;
    private HashSet<TraitHediffRuntimeInstance>? coveredLocal;

    private void IndexDependencies(TraitHediffRuntimeInstance instance, HediffApplicationConfig config)
    {
        foreach (var checker in config.GetCheckerConfigs())
        {
            string id = checker.CheckerId;
            if (string.IsNullOrEmpty(id))
            {
                unknownDependencies.Add(instance);
                continue;
            }
            if (id == "PawnColonyTrait")
            {
                bool resolved = false;
                if (checker.Parameters != null)
                {
                    foreach (var parameter in checker.Parameters)
                    {
                        if (parameter.key != "requiredTrait" || string.IsNullOrEmpty(parameter.value)) continue;
                        if (!colonyDependents.TryGetValue(parameter.value, out var dependents))
                            colonyDependents.Add(parameter.value, dependents = []);
                        dependents.Add(instance);
                        resolved = true;
                    }
                }
                if (!resolved) unknownDependencies.Add(instance);
            }
            else if (id is not ("PawnDraft" or "PawnWeather" or "PawnLight" or "PawnGameCondition"
                or "PawnSick" or "PawnMood" or "PawnSpaceHabitat") &&
                !id.StartsWith("PawnNeed_", StringComparison.Ordinal) &&
                !id.StartsWith("PawnHediff_", StringComparison.Ordinal))
            {
                // 第三方检测器可能读取任意角色的特性，保留全量兜底。
                unknownDependencies.Add(instance);
            }
        }
    }

    internal static void NotifyTraitChanged(Pawn pawn, TraitDef trait, bool alreadyRegistered)
    {
        var manager = GetManager();
        if (manager == null || Current.ProgramState != ProgramState.Playing) return;
        if (manager.eventBuckets == null || manager.unknownDependencies.Count != 0)
        {
            TriggerFullHediffCheck();
            return;
        }

        // 新增实例在 RegisterPawn 中已经执行过一次。本地其他条件可能受其影响。
        if (manager.runtimeInstancesIndex.TryGetValue(pawn, out var local))
        {
            // 只在同一批且全部本地实例已入队时省去重复遍历。跨角色依赖仍逐项处理。
            if (fullCheckBatchDepth > 0 && !manager.flushingChecks && ReferenceEquals(manager.coveredLocal, local))
                PerfMonitor.Add(PerfCounter.LocalMerged);
            else
            {
                foreach (var instance in local)
                    if (!alreadyRegistered || instance.traitDef != trait)
                        manager.QueueCheck(instance);
                if (!alreadyRegistered && fullCheckBatchDepth > 0 && !manager.flushingChecks)
                    manager.coveredLocal = local;
            }
        }

        if (manager.colonyDependents.TryGetValue(trait.defName, out var dependents))
            foreach (var instance in dependents)
                if (!alreadyRegistered || instance.pawn != pawn || instance.traitDef != trait)
                    manager.QueueCheck(instance);

        if (fullCheckBatchDepth == 0) manager.FlushTraitChanges();
    }

    internal void RefreshSilencedSource(Pawn pawn, TraitDef trait)
    {
        if (!runtimeInstancesIndex.TryGetValue(pawn, out var local)) return;
        foreach (var instance in local)
            if (instance.traitDef == trait)
                instance.RefreshOwnedHediffCaches();
    }

    private void QueueCheck(TraitHediffRuntimeInstance instance)
    {
        if (instance != null && queuedChecks.Add(instance))
            checkQueue.Enqueue(instance);
    }

    private void FlushTraitChanges()
    {
        coveredLocal = null;
        if (flushingChecks || checkQueue.Count == 0) return;
        flushingChecks = true;
        try
        {
            // 第三方回调可能循环触发特性变化。每轮至多处理一遍实例总数，余项下次调度继续。
            int remaining = Math.Max(RuntimeInstances.Count, checkQueue.Count);
            while (remaining-- > 0 && checkQueue.TryDequeue(out var instance))
            {
                queuedChecks.Remove(instance);
                var pawn = instance.pawn;
                if (pawn == null || pawn.Dead || pawn.Destroyed) continue;
                if (eventBuckets == null ? !RuntimeInstances.Contains(instance)
                    : !runtimeInstancesIndex.TryGetValue(pawn, out var current) || !current.Contains(instance))
                    continue;
                try { instance.Tick(true); }
                catch (Exception ex) { LogUtil.Error($"Trait refresh error for {pawn.LabelShort}: {ex}"); }
            }
        }
        finally { flushingChecks = false; }
    }
}
