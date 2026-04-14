using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.PatchSystem.Social
{
    /// <summary>
    /// 社交管理模块 - 统一处理所有与社交相关的补丁
    /// 包括：消息系统、Pawn生成时的特性消息检查等
    /// </summary>
    public class PatchManager_Social_社交管理 : IPatchModule
    {
        public string ModuleName => "Social";
        public string ModuleDescription => "处理社交相关事件，包括消息系统、Pawn生成检查等";

        public void Patch(Harmony harmony)
        {
            // 注册Pawn生成时的消息检查补丁
            harmony.Patch(
                AccessTools.Method(typeof(Pawn), "SpawnSetup"),
                postfix: new HarmonyMethod(typeof(Pawn_SpawnSetup_Patch), nameof(Pawn_SpawnSetup_Patch.Postfix))
            );
        }

        public void Unpatch(Harmony harmony)
        {
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn), "SpawnSetup"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
        }

        /// <summary>
        /// 补丁：角色生成时检查特性消息
        /// </summary>
        public static class Pawn_SpawnSetup_Patch
        {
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
                            var instances = manager.RuntimeInstances.FindAll(ri => ri != null && ri.pawn == __instance);
                            foreach (var instance in instances)
                            {
                                instance?.Tick(true);
                            }
                        }

                        // 清理孤儿技能
                        TraitAbilityUtility.CleanupOrphanedAbilities(__instance);
                    }
                    catch (System.Exception ex)
                    {
                        Log.Error($"[QING_Traits] Pawn_SpawnSetup_Patch error: {ex.Message}\n{ex.StackTrace}");
                    }
                });
            }
        }
    }
}
