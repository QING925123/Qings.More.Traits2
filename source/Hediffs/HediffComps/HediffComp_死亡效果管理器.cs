using Verse;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace QING_Traits
{
    /// <summary>
    /// 死亡效果管理器 - 管理所有死亡时触发的效果
    /// </summary>
    public class HediffComp_DeathEffectManager : HediffComp
    {
        public HediffCompProperties_DeathEffectManager Props => (HediffCompProperties_DeathEffectManager)props;

        public override void CompPostMake()
        {
            base.CompPostMake();
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            InitializeEffects();
        }

        private void InitializeEffects()
        {
            Props.ResolveReferences();
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);

            if (parent?.pawn != null && parent.pawn.Dead && Props.deathEffects.Count > 0)
            {
                ExecuteDeathEffects();
            }
        }

        private void ExecuteDeathEffects()
        {
            try
            {
                if (parent?.pawn == null || !parent.pawn.Dead)
                {
                    return;
                }

                if (DeathEffectTracker.IsExecuting(parent.pawn.thingIDNumber))
                {
                    return;
                }

                DeathEffectTracker.StartExecution(parent.pawn.thingIDNumber);

                IntVec3 position = parent.pawn.PositionHeld;
                Map map = parent.pawn.MapHeld;

                int index = 0;
                foreach (var effect in Props.deathEffects)
                {
                    try
                    {
                        if (parent?.pawn == null || !parent.pawn.Dead || map == null)
                        {
                            break;
                        }

                        effect.Execute(parent.pawn);
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[QING_Traits] 死亡效果执行错误 (效果: {effect.label}): {ex}");
                    }
                    index++;
                }

                DeathEffectTracker.EndExecution(parent.pawn.thingIDNumber);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 死亡效果管理器执行错误: {ex}");
                if (parent?.pawn != null)
                {
                    DeathEffectTracker.EndExecution(parent.pawn.thingIDNumber);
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

    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.SetDead))]
    public static class DeathEffect_Pawn_HealthTracker_SetDead_Patch
    {
        private static bool Prefix(Pawn_HealthTracker __instance)
        {
            if (GetInstanceField(typeof(Pawn_HealthTracker), __instance, "pawn") is Pawn pawn && pawn.Dead)
            {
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
