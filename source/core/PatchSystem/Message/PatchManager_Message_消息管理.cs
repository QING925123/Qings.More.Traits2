using HarmonyLib;
using RimWorld;
using System;
using System.Linq;
using Verse;

namespace QING_Traits.PatchSystem.Message;

/// <summary>
/// 消息管理模块 - 处理与消息系统相关的补丁
/// </summary>
public class PatchManager_Message_消息管理 : IPatchModule
{
    /// <summary>
    /// 模块名称
    /// </summary>
    public string ModuleName => "Message";
    
    /// <summary>
    /// 模块描述
    /// </summary>
    public string ModuleDescription => "处理与消息系统相关的补丁，包括角色生成时的特性消息和健康状态管理";

    /// <summary>
    /// 应用补丁
    /// </summary>
    /// <param name="harmony">Harmony实例</param>
    public void Patch(Harmony harmony)
    {
        // 注册消息系统补丁
        RegisterMessagePatches(harmony);
    }

    /// <summary>
    /// 注册消息系统补丁
    /// </summary>
    /// <param name="harmony">Harmony实例</param>
    private void RegisterMessagePatches(Harmony harmony)
    {
        // 注册角色生成时检查特性消息的补丁
        harmony.Patch(
            AccessTools.Method(typeof(Pawn), nameof(Pawn.SpawnSetup)),
            postfix: new HarmonyMethod(typeof(Pawn_SpawnSetup_Patch), nameof(Pawn_SpawnSetup_Patch.Postfix))
        );
    }

    /// <summary>
    /// 补丁：角色生成时检查特性消息
    /// </summary>
    public static class Pawn_SpawnSetup_Patch
    {
        /// <summary>
        /// 后置补丁：在角色生成时检查特性消息
        /// </summary>
        /// <param name="__instance">生成的角色</param>
        /// <param name="map">生成的地图</param>
        /// <param name="respawningAfterLoad">是否是重新加载</param>
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance, Map map, bool respawningAfterLoad)
        {
            _ = map;
            
            // 只处理非重生的情况（第一次出现）
            if (!respawningAfterLoad && __instance.Faction == Faction.OfPlayer)
            {
                Qing_MessagePatcher.CheckTraitMessages(__instance);
            }
            
            // 关键修复：只在游戏进入 Playing 状态后才处理健康状态
            // 避免在地图生成阶段（如派系领袖生成）时出现空引用异常
            if (__instance == null || __instance.Dead || __instance.Destroyed)
            {
                return;
            }
            
            // 只在游戏进入 Playing 状态后处理
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }
            
            // 确保角色有基本的初始化（health、story等）
            if (__instance.health == null || __instance.story == null)
            {
                return;
            }
            
            // 延迟执行健康状态处理，避免在Notify_Spawned()遍历过程中修改集合
            // 使用LongEventHandler确保在当前帧所有遍历操作完成后再执行
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                try
                {
                    // 检查pawn是否仍然有效
                    if (__instance == null || __instance.Dead || __instance.Destroyed || __instance.Map == null)
                    {
                        return;
                    }
                    
                    // 注册Pawn到健康状态管理器
                    GameComponent_HediffExtension.RegisterPawn(__instance);
                    
                    // 触发即时检查，确保健康状态立即应用
                    var manager = GameComponent_HediffExtension.GetManager();
                    if (manager != null && manager.RuntimeInstances != null)
                    {
                        var instances = manager.RuntimeInstances.Where(ri => ri != null && ri.pawn == __instance).ToList();
                        foreach (var instance in instances)
                        {
                            instance?.Tick(true);
                        }
                    }
                    
                    // 清理孤儿技能
                    TraitAbilityUtility.CleanupOrphanedAbilities(__instance);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_Traits] Pawn_SpawnSetup_Patch error: {ex.Message}\n{ex.StackTrace}");
                }
            });
        }
    }

    public void Unpatch(Harmony harmony)
    {
        // 移除消息系统补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(Pawn), nameof(Pawn.SpawnSetup)),
            HarmonyPatchType.Postfix,
            harmony.Id
        );

        // 移除健康状态管理补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), 
                [typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)]),
            HarmonyPatchType.Postfix,
            harmony.Id
        );
    }
}