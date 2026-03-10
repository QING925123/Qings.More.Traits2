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
    /// 安全地检查一个特性是否是本模组定义的 Qing 特性
    /// 先验证 degree 是否存在于该特性的 degreeDatas 中，避免访问 CurrentData 时报错
    /// </summary>
    /// <param name="trait">要检查的特性</param>
    /// <returns>是否是本模组定义的 Qing 特性</returns>
    private static bool IsQingTrait(Trait trait)
    {
        if (trait?.def?.degreeDatas == null) return false;

        // 检查当前 degree 是否在有效的 degreeDatas 中
        // 这是必要的，因为某些原版特性（如 Industriousness）没有 degree 0
        // 如果直接访问 CurrentData 会触发 "found no data at degree X" 的警告
        bool hasValidDegreeData = trait.def.degreeDatas.Any(dd => dd.degree == trait.Degree);
        if (!hasValidDegreeData) return false;

        // 现在安全地访问 CurrentData，检查是否是本模组的 TraitDegreeData_Qing 类型
        return trait.CurrentData is TraitDegreeData_Qing;
    }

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
        // 使用 IsQingTrait 方法安全地检查，避免访问无效 degree 的 CurrentData
        if (!pawn.Dead && !pawn.Destroyed && IsQingTrait(trait))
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
    /// </summary>
    public static void OnTraitRemoved(Pawn pawn, Trait trait)
    {
        if (pawn == null) return;

        // 1. 处理技能解绑
        TraitAbilityUtility.OnTraitRemoved(pawn, trait);

        // 2. 处理健康状态解绑（新框架）
        TraitHediffUtility.OnTraitRemoved(pawn, trait);

        // 3. 如果是 Qing 特性，则从管理器中注销（旧框架）
        // 使用 IsQingTrait 方法安全地检查
        if (IsQingTrait(trait) && trait.CurrentData is TraitDegreeData_Qing currentData)
        {
            Manager?.RemoveQingData(pawn, currentData);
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