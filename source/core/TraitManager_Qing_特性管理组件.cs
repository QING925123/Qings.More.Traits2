using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits;

/// <summary>
/// 特性管理组件 - 负责管理特性的添加、移除和状态更新
/// </summary>
public static class Qing_TraitManager
{
    /// <summary>
    /// 快捷访问当前游戏的 Qing 特性管理器组件
    /// </summary>
    public static GameComponent_QingTraits Manager => Current.Game.GetComponent<GameComponent_QingTraits>();

    /// <summary>
    /// 当特性被添加时的处理逻辑
    /// </summary>
    public static void OnTraitAdded(Pawn pawn, Trait trait)
    {
        if (pawn == null) return;

        // 1. 处理基于特性的主动技能绑定
        TraitAbilityUtility.OnTraitAdded(pawn, trait);

        // 2. 处理基于特性的健康状态绑定（新框架）
        TraitHediffUtility.OnTraitAdded(pawn, trait);

        // 3. 处理基于特性的自定义消息
        Qing_MessagePatcher.OnTraitAdded(pawn, trait);

        // 4. 如果是本模组定义的 Qing 特性，则创建运行时实例（旧框架）
        // 直接检查类型，简化逻辑
        if (!pawn.Dead && !pawn.Destroyed && trait?.CurrentData is TraitDegreeData_Qing)
        {
            Manager?.UpdateQingData(pawn);

            // 5. 延迟应用Hediff（旧框架）
            if (Current.ProgramState == ProgramState.Playing)
            {
                var instances = Manager?.RuntimeInstances.FindAll(ri => ri.p == pawn);
                if (instances != null)
                {
                    foreach (var inst in instances)
                    {
                        inst.CheckHediffGive(-1);
                    }
                }
            }
        }
    }

    /// <summary>
    /// 当特性被移除时的处理逻辑
    /// 强制移除所有相关的健康状态
    /// </summary>
    public static void OnTraitRemoved(Pawn pawn, Trait trait)
    {
        if (pawn == null) return;

        if (Qing_Mod.Settings.ShowDebugLog)
            Log.Message($"[特性管理] 开始移除特性: {pawn.LabelShort} - {trait?.def?.defName ?? "null"}");

        // 1. 处理技能解绑
        TraitAbilityUtility.OnTraitRemoved(pawn, trait);

        // 2. 处理健康状态解绑（新框架）
        TraitHediffUtility.OnTraitRemoved(pawn, trait);

        // 3. 如果是 Qing 特性，则从管理器中注销（旧框架）
        // 直接检查类型，简化逻辑
        if (trait?.CurrentData is TraitDegreeData_Qing currentData)
        {
            if (Qing_Mod.Settings.ShowDebugLog)
                Log.Message($"[特性管理] 检测到旧框架特性: {trait.def.defName}, CurrentData类型: {currentData.GetType().Name}");

            if (currentData.hediffApplications != null)
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    Log.Message($"[特性管理] 找到 {currentData.hediffApplications.Count} 个健康状态配置");

                // 关键修复：无论是否找到运行时实例，都使用强制移除
                // 因为存档加载后，运行时实例中的引用可能已失效
                ForceRemoveHediffsByDef(pawn, currentData.hediffApplications);

                // 同时尝试从管理器中移除实例（如果存在）
                var manager = Manager;
                var inst = manager?.RuntimeInstances.FirstOrDefault(ri => ri.p == pawn && ri.data == currentData);
                if (inst != null)
                {
                    if (Qing_Mod.Settings.ShowDebugLog)
                        Log.Message($"[特性管理] 找到运行时实例并移除");
                    manager.RuntimeInstances.Remove(inst);
                }
            }
            else
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    Log.Message($"[特性管理] 警告: hediffApplications 为空");
            }
        }
        else
        {
            if (Qing_Mod.Settings.ShowDebugLog)
                Log.Message($"[特性管理] 不是旧框架特性，跳过旧框架处理. CurrentData类型: {trait?.CurrentData?.GetType().Name ?? "null"}");
        }
    }

    /// <summary>
    /// 强制移除指定健康状态定义的所有实例
    /// 不依赖于 RuntimeInstance 或 HediffComp_TraitSource
    /// </summary>
    private static void ForceRemoveHediffsByDef(Pawn pawn, List<TraitDegreeData_Qing.HediffApplication> applications)
    {
        if (pawn?.health?.hediffSet == null || applications == null) return;

        if (Qing_Mod.Settings.ShowDebugLog)
            Log.Message($"[特性管理] ForceRemoveHediffsByDef 开始执行，配置数量: {applications.Count}");

        // 收集所有需要移除的健康状态定义
        var hediffDefsToRemove = applications
            .Where(app => app.hediffDef != null)
            .Select(app => app.hediffDef)
            .ToHashSet();

        if (Qing_Mod.Settings.ShowDebugLog)
            Log.Message($"[特性管理] 需要移除的健康状态定义: {string.Join(", ", hediffDefsToRemove.Select(h => h.defName))}");

        // 收集所有需要移除的健康状态
        var hediffsToRemove = new List<Hediff>();
        foreach (var hediff in pawn.health.hediffSet.hediffs)
        {
            if (hediffDefsToRemove.Contains(hediff.def))
            {
                hediffsToRemove.Add(hediff);
            }
        }

        if (Qing_Mod.Settings.ShowDebugLog)
            Log.Message($"[特性管理] 找到 {hediffsToRemove.Count} 个需要移除的健康状态");

        // 移除所有匹配的健康状态
        foreach (var hediff in hediffsToRemove)
        {
            if (Qing_Mod.Settings.ShowDebugLog)
                Log.Message($"[特性管理] 移除健康状态: {hediff.def.defName}");
            pawn.health.RemoveHediff(hediff);
        }

        if (Qing_Mod.Settings.ShowDebugLog && hediffsToRemove.Count > 0)
        {
            Log.Message($"[特性管理] 强制移除了 {pawn.LabelShort} 的 {hediffsToRemove.Count} 个健康状态");
        }
    }

    /// <summary>
    /// 当 pawn 死亡时的处理逻辑
    /// </summary>
    public static void OnPawnDeath(Pawn pawn, DamageInfo? dinfo)
    {
        if (pawn == null || Current.ProgramState != ProgramState.Playing) return;

        var manager = Manager;
        if (manager == null) return;

        // 1. 被害者处理：找到所有以该小人为来源的运行实例，触发死亡清理逻辑
        var instances = manager.RuntimeInstances.Where(ri => ri.p == pawn).ToList();
        foreach (var inst in instances)
        {
            inst.OnPawnDeath();
        }

        // 新框架：通知死亡事件
        GameComponent_HediffExtension.NotifyPawnDeath(pawn);

        // 2. 击杀者处理：识别凶手并通知其特性实例
        if (dinfo.HasValue && dinfo.Value.Instigator is Pawn killer && !killer.Dead)
        {
            // 旧框架处理
            var killerInstances = manager.RuntimeInstances.Where(ri => ri.p == killer).ToList();
            if (killerInstances.Any())
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    LogUtil.Message($"[特性管理] 检测到 {killer.LabelShort} 击杀了 {pawn.LabelShort}，准备分发事件");

                foreach (var inst in killerInstances)
                {
                    inst.NotifyKilled(pawn);
                    // 立即触发一次强制检查 (-1)，让击杀效果瞬间出现
                    inst.CheckHediffGive(-1);
                }
            }

            // 新框架处理：通知新框架的击杀事件
            GameComponent_HediffExtension.NotifyKill(killer, pawn);
        }
    }

    /// <summary>
    /// 当 pawn 复活时的处理逻辑
    /// </summary>
    public static void OnPawnResurrected(Pawn pawn)
    {
        if (pawn == null || Current.ProgramState != ProgramState.Playing) return;

        // 重新将小人注册到管理器，并触发一次即时检查
        Manager?.UpdateQingData(pawn);
        var instances = Manager?.RuntimeInstances.Where(ri => ri.p == pawn).ToList();
        if (instances != null)
        {
            foreach (var inst in instances)
            {
                inst.CheckHediffGive(-1);
            }
        }
    }
}
