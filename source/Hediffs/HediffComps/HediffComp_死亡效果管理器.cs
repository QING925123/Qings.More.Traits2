using Verse;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace QING_Traits
{
    /// <summary>
    /// 死亡效果管理器 - 统一通过通用奖励执行器处理所有死亡后效果
    /// </summary>
    public class HediffComp_DeathEffectManager : HediffComp
    {
        public HediffCompProperties_DeathEffectManager Props => (HediffCompProperties_DeathEffectManager)props;

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);

            Pawn p = parent?.pawn;
            if (p == null) return;
            if (Props.rewards == null || Props.rewards.Count == 0) return;

            // ===== 【关键修复】在 Notify_PawnDied 被调用的瞬间立刻捕获 Position/Map =====
            // RimWorld 死亡时序：SetDead -> Notify_PawnDied -> 生成Corpse -> DeSpawn(p)
            // 此刻虽然 pawn.Dead=true，但尸体还没DeSpawn，PositionHeld和MapHeld通常还是有效的
            // 但通用奖励执行器的Simple入口用 selfPawn.Spawned 做判断，DeSpawn后就会丢Map
            // 所以这里必须主动抓下来，绕开 Simple 版本的 Spawned 守卫
            IntVec3 position = p.PositionHeld.IsValid ? p.PositionHeld : p.Position;
            Map map = p.MapHeld ?? p.Map;

            // 如果还是拿不到Map（例如pawn还没生成就被销毁），再尝试从 DrawPos/ParentHolder 兜底
            if (map == null && p.SpawnedOrAnyParentSpawned)
            {
                map = p.MapHeld;
            }

            if (map == null || !position.IsValid)
            {
                LogUtil.Warning($"[QING_Traits] 死亡效果触发失败：位置/地图无效（pawn={p.LabelShort}），" +
                                $"死亡效果不会执行。");
                return;
            }

            ExecuteDeathEffects(p, map);
        }

        /// <summary>
        /// 执行死亡奖励列表
        /// 防重入 + 调用通用奖励执行器一行完成所有效果
        /// 显式传入已捕获的 map，避免 Spawned=false 后失效
        /// </summary>
        private void ExecuteDeathEffects(Pawn deadPawn, Map map)
        {
            try
            {
                if (deadPawn == null) return;

                // 防重入：防止同一个pawn的死亡效果被重复触发多次
                if (DeathEffectTracker.IsExecuting(deadPawn.thingIDNumber))
                {
                    return;
                }

                DeathEffectTracker.StartExecution(deadPawn.thingIDNumber);

                // ===== 统一入口：用已保存的 map，而不是奖励执行器的 Simple(selfPawn.Spawned) =====
                // traitHolder = organizer = 死亡的pawn
                // 注意：奖励系统内部 Explosion / VisualEffect / HediffInRadius 三函数的 !Spawned 守卫
                //       已同步放宽为 position.IsValid + map!=null（见奖励执行器代码）
                QING_TraitRewardExecutor.ExecuteRewardList(Props.rewards, deadPawn, deadPawn, map);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 死亡效果管理器执行错误: {ex}");
            }
            finally
            {
                // 无论成功失败都必须解除防重入，避免状态残留
                if (deadPawn != null)
                {
                    DeathEffectTracker.EndExecution(deadPawn.thingIDNumber);
                }
            }
        }

        public override string CompTipStringExtra
        {
            get
            {
                var statusLabel = Props.GetStatusLabel();
                if (!statusLabel.NullOrEmpty())
                {
                    return "QING_DeathEffect_Status_Prefix".Translate(statusLabel);
                }
                return base.CompTipStringExtra;
            }
        }
    }

    /// <summary>
    /// 死亡效果防重入追踪器
    /// 同一个pawn的死亡效果在一次SetDead流程中只会被执行一次
    /// </summary>
    public static class DeathEffectTracker
    {
        private static readonly HashSet<int> executingPawns = [];

        public static bool IsExecuting(int pawnId)
        {
            return executingPawns.Contains(pawnId);
        }

        public static void StartExecution(int pawnId)
        {
            executingPawns.Add(pawnId);
        }

        public static void EndExecution(int pawnId)
        {
            executingPawns.Remove(pawnId);
        }
    }

    /// <summary>
    /// 爆炸防重入追踪器（保留，供奖励系统爆炸效果可能的重入场景兜底）
    /// </summary>
    public static class ExplosionTracker
    {
        private static readonly HashSet<int> explodingPawns = [];

        public static bool IsExploding(int pawnId)
        {
            return explodingPawns.Contains(pawnId);
        }

        public static void StartExplosion(int pawnId)
        {
            explodingPawns.Add(pawnId);
        }

        public static void EndExplosion(int pawnId)
        {
            explodingPawns.Remove(pawnId);
        }
    }

    /// <summary>
    /// 补丁：防止 Pawn_HealthTracker.SetDead 被重复调用导致的多次死亡效果
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.SetDead))]
    public static class DeathEffect_Pawn_HealthTracker_SetDead_Patch
    {
        private static bool Prefix(Pawn_HealthTracker __instance)
        {
            if (GetInstanceField(typeof(Pawn_HealthTracker), __instance, "pawn") is Pawn pawn && pawn.Dead)
            {
                // 已经是Dead状态，跳过重复调用
                return false;
            }
            return true;
        }

        private static object GetInstanceField(Type type, object instance, string fieldName)
        {
            BindingFlags bindFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            FieldInfo field = type.GetField(fieldName, bindFlags);
            return field?.GetValue(instance);
        }
    }

    /// <summary>
    /// 补丁：防止 Thing.Destroy 被重复调用
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.Destroy))]
    public static class DeathEffect_Thing_Destroy_Patch
    {
        private static bool Prefix(Thing __instance)
        {
            if (__instance.Destroyed)
            {
                return false;
            }
            return true;
        }
    }
}
