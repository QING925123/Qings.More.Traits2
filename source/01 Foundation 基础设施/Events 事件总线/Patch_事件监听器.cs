using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 事件驱动架构 — 事件监听器补丁集合
    ///
    /// 拦截游戏原生事件，将状态变化通知给 GameComponent_HediffExtension 的事件桶系统，
    /// 替代原来每60Tick的全量轮询模式。
    ///
    /// 注意：GameCondition 类别因方法名版本兼容性问题未使用Harmony钩子，
    ///       归入兜底轮询（600Tick）处理，对实际体验无影响（游戏条件变化极低频）
    /// </summary>
    public static class Patch_事件监听器
    {
        #region 征召状态变化

        [HarmonyPatch(typeof(JobDriver_Wait), "MakeNewToils")]
        [QingPatchOwner("Event")]
        public static class Patch_JobDriverWait_MakeNewToils_Prefix
        {
            private static void Prefix(JobDriver_Wait __instance)
            {
                var pawn = __instance.pawn;
                if (pawn == null || pawn.Faction != Faction.OfPlayer) return;

                try
                {
                    GameComponent_HediffExtension.OnDraftStateChanged(pawn);
                }
                catch (System.Exception ex)
                {
                    LogUtil.Error($"Draft event error for {pawn.LabelShort}: {ex}");
                }
            }
        }

        #endregion

        #region Pawn Spawn/Despawn（范围效果刷新 + Ticker注册）

        [HarmonyPatch(typeof(Thing), "SpawnSetup")]
        [QingPatchOwner("Event")]
        public static class Patch_Pthing_SpawnSetup_Postfix
        {
            private static void Postfix(Thing __instance, Map map, bool respawningAfterLoad)
            {
                if (__instance is not Pawn pawn) return;
                MapTraitCache.RosterChanged();
                if (pawn.Faction != Faction.OfPlayer) return;

                try
                {
                    GameComponent_HediffExtension.RegisterSinglePawn(pawn);
                    GameComponent_TraitWorkerTicker.ReevaluateActiveStatus(pawn);
                    if (!respawningAfterLoad && Current.ProgramState == ProgramState.Playing && pawn.Spawned)
                        History.GameComponent_TraitHistory.Instance?.Visit(pawn, map);
                }
                catch (System.Exception ex)
                {
                    LogUtil.Error($"SpawnSetup event error: {ex}");
                }
            }
        }

        [HarmonyPatch(typeof(Thing), "DeSpawn")]
        [QingPatchOwner("Event")]
        public static class Patch_Pthing_DeSpawn_Postfix
        {
            private static void Postfix(Thing __instance, DestroyMode mode = DestroyMode.Vanish)
            {
                if (__instance is not Pawn pawn) return;
                MapTraitCache.RosterChanged();

                try
                {
                    GameComponent_QING_YWZManager.Existing?.NotifyDespawned(pawn);
                    if (pawn.Faction != Faction.OfPlayer) return;
                    GameComponent_HediffExtension.NotifyPawnLeftMap(pawn);
                    GameComponent_TraitWorkerTicker.UnregisterActivePawn(pawn);
                }
                catch (System.Exception ex)
                {
                    LogUtil.Error($"DeSpawn event error: {ex}");
                }
            }
        }

        #endregion
    }
}
