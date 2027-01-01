using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using System;
using Verse;
using QING_Traits.EventBus;
using QING_Traits.EventSystem;

namespace QING_Traits.PatchSystem.Kill
{
    /// <summary>
    /// 击杀管理模块 - 统一处理所有与Pawn死亡相关的补丁
    /// 包括：心慈手软心情惩罚、机械师网络缓存清理
    /// </summary>
    public class PatchManager_Kill_击杀管理 : IPatchModule
    {
        public string ModuleName => "Kill";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 注册 Pawn.Kill 补丁
            harmony.Patch(
                AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                prefix: new HarmonyMethod(typeof(Pawn_Kill_Patch), nameof(Pawn_Kill_Patch.Kill_Pre)),
                postfix: new HarmonyMethod(typeof(Pawn_Kill_Patch), nameof(Pawn_Kill_Patch.Kill_Post))
            );

            // 注册复活补丁
            harmony.Patch(
                AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.Notify_Resurrected)),
                postfix: new HarmonyMethod(typeof(Pawn_Resurrected_Patch), nameof(Pawn_Resurrected_Patch.Postfix))
            );
        }

        public void Unpatch(Harmony harmony)
        {
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                HarmonyPatchType.Prefix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.Notify_Resurrected)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
        }

        /// <summary>
        /// 补丁：拦截小人的死亡事件
        /// 用于处理那些标记为"死后消失"的特性效果，以及触发"击杀获得"效果
        /// </summary>
        public static class Pawn_Kill_Patch
        {
            /// <summary>
            /// 前置补丁：在小人断气的一瞬间触发事件
            /// </summary>
            internal static void Kill_Pre(Pawn __instance, DamageInfo? dinfo,
                out (StarArchive record, Map map, IntVec3 cell, Caravan caravan, System.Collections.Generic.List<Pawn> owners, FriendDeath friends) __state)
            {
                __state = default;
                if (__instance?.health?.hediffSet.HasHediff(StarDefs.QING_StarAvatar) == true)
                    __state = (StarArchives.CurrentArchive?.FindRecord(__instance), __instance.MapHeld,
                        __instance.PositionHeld, __instance.GetCaravan(), null, default);
                if (__instance == null || Current.ProgramState != ProgramState.Playing) return;

                __state.owners = History.GameComponent_TraitHistory.CaptureOwners(__instance);
                // Kill 内可能解除关系。此处只取快照，确认实际死亡后才结算。
                __state.friends = FriendDeath.Capture(__instance);
                // 触发殖民者死亡事件（事件总线）
                Pawn killer = null;
                if (dinfo.HasValue && dinfo.Value.Instigator is Pawn instigator)
                {
                    killer = instigator;
                }

                Qing_EventManager.Instance?.TriggerEvent(new PawnKilledEvent(__instance, dinfo, killer));

                // 分发到 TraitWorker v2.0 框架
                TraitWorkerDispatch.OnPawnKilled(__instance, dinfo);
            }

            /// <summary>
            /// 后置补丁：在小人死亡完成后进行处理
            /// 统一入口：所有需要监听 Pawn.Kill 事件的逻辑都在这里分发
            /// 包括：心慈手软心情惩罚、机械师网络缓存清理
            /// </summary>
            internal static void Kill_Post(Pawn __instance, DamageInfo? dinfo,
                (StarArchive record, Map map, IntVec3 cell, Caravan caravan, System.Collections.Generic.List<Pawn> owners, FriendDeath friends) __state)
            {
                // 入口检查：只检查null
                // 注意：Postfix执行时Pawn已经被Kill()标记为Destroyed，这是正常行为！
                if (__instance == null) return;

                if (__instance.Dead && __state.owners != null)
                    foreach (var owner in __state.owners)
                        History.GameComponent_TraitHistory.Instance?.Bond(owner, __instance, died: true);

                if (__instance.Dead) __state.friends.Complete(__instance, dinfo?.Instigator as Pawn);

                __state.record?.Shatter(__state.map, __state.cell, __state.caravan);

                // ===== 0. 蹒跚怪：把已死亡的突变体从 SpawnedShamblers 注册表摘除 =====
                // 原版缺陷（1.7.9782 实证）：
                //   Pawn.Kill 收尾时 PawnComponentsUtility.RemoveComponentsOnKilled 会把 pawn.mindState 置 null；
                //   但 MapPawns.DeRegisterPawn 并不清 shamblersSpawned，清它的唯一入口是
                //   Hediff_Shambler.PreRemoved → DeregisterShambler，而蹒跚怪死亡时 hediff 不会被移除。
                //   → 死蹒跚怪带着「mindState == null」永久留在列表里。
                //   → 同伴被攻击时 MutantUtility.ActivateNearbyShamblers 遍历到它，
                //     调用 Hediff_Shambler.Notify_DelayedAlert 读 mindState.enemyTarget，抛空引用异常；
                //   → 异常被 Pawn_HealthTracker.HealthTickInterval 捕获后原版直接 "Removing hediff"，
                //     把那只【还活着】的蹒跚怪的 Shambler 状态强行移除 —— 玩家看到【全身-蹒跚怪】消失。
                // 这里在死亡瞬间主动反注册，从源头切断异常源；
                // DeregisterShambler 内部有 ModLister.CheckAnomaly 会报错，所以必须先判 DLC。
                if (ModsConfig.AnomalyActive && __instance.Dead)
                {
                    try
                    {
                        // 只处理蹒跚怪突变体，其它突变体不受影响
                        if (__instance.mutant != null && __instance.mutant.Def == MutantDefOf.Shambler)
                        {
                            // 死亡后 ParentHolder 是尸体，MapHeld 通常仍有值；用 ?. 兜底避免异常
                            __instance.MapHeld?.mapPawns?.DeregisterShambler(__instance);
                        }
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[Kill模块] 蹒跚怪反注册异常: {ex}");
                    }
                }

                // ===== 1. 机械师网络：死亡缓存清理（无需击杀者信息） =====
                try
                {
                    MechanistNetwork_NotificationCache.OnPawnDeath(__instance);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[Kill模块] 机械师网络死亡清理异常: {ex}");
                }

                // ===== 1.5 双亲离世：检查死者的子女是否"双亲皆已离世"（无需击杀者信息） =====
                // 事件节点 ParentsBothDied 的判定入口在 PatchManager_EventTriggerNodes；
                // Pawn.Kill 由本模块统一占用，因此不另开补丁，只在这里回调（符合补丁合并纪律）
                try
                {
                    PatchManager_EventTriggerNodes.TriggerParentsBothDied(__instance);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[Kill模块] 双亲离世节点判定异常: {ex}");
                }

                // ===== 1.8 记仇：仇人/恩人死亡的人际反应（无需击杀者信息） =====
                // 只关心「谁死了」，不关心「谁杀的」——环境死亡、动物咬死同样算数。
                // Pawn.Kill 由本模块统一占用，按补丁合并纪律不另开 Postfix，只在这里回调。
                try
                {
                    QING_Traits.Patches.Patch_记仇_恩怨系统.NotifyPawnDied(__instance);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[Kill模块] 记仇死亡处理异常: {ex}");
                }

                // 以下逻辑需要击杀者信息
                if (dinfo == null) return;
                if (dinfo.Value.Instigator is not Pawn killer) return;

                // ===== 2. 心慈手软：杀人心情惩罚 =====
                try
                {
                    HeartSoft_KillHandler.TryProcessKill(killer, __instance);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[Kill模块] 心慈手软击杀处理异常: {ex}");
                }
            }
        }

        /// <summary>
        /// 补丁：拦截小人的复活事件
        /// 用于重新激活死后消失的特性效果
        /// </summary>
        public static class Pawn_Resurrected_Patch
        {
            public static void Postfix(Pawn_HealthTracker __instance, Pawn ___pawn)
            {
                _ = __instance;
                if (___pawn == null || Current.ProgramState != ProgramState.Playing) return;

                using var sample = PerfMonitor.MeasureRiseNotify(___pawn);
                // 触发殖民者复活事件（事件总线）
                Qing_EventManager.Instance?.TriggerEvent(new PawnResurrectedEvent(___pawn));

                // 分发到 TraitWorker v2.0 框架
                TraitWorkerDispatch.OnPawnResurrected(___pawn);
                if (___pawn.RaceProps.Animal) BestFriend.AnimalReturned(___pawn);

                // 触发"死而复生"特性获得事件（节点框架：概率/冷却/每人一次/奖励由 XML 的 QING_EventDef 控制）
                // Notify_Resurrected 是原版所有复活路径（复活药水/仪式等）的统一回调，
                // 比拦截 JobDriver_Resurrect 更可靠（2026-08-13 修复）
                PatchManager_EventTriggerNodes.TriggerSingle(QING_EventTriggerNodeType.Resurrected, ___pawn);
            }
        }
    }
}

