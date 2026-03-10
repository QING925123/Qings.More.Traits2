using Verse;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace QING_Traits
{
    // 殉爆健康状态 - 改为英文类名
    public class HediffComp_XunBao : HediffComp
    {
        // 定义我们的组件属性
        public HediffCompProperties_XunBao Props => (HediffCompProperties_XunBao)props;

        // 修正后的Notify_PawnDied方法签名
        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);

            // 只在宿主实际死亡时执行
            if (parent.pawn.Dead)
            {
                ExecuteExplosion();
            }
        }

        // 执行爆炸效果
        private void ExecuteExplosion()
        {
            try
            {
                // 记录当前正在爆炸的角色ID，防止重复爆炸
                if (ExplosionTracker.IsExploding(parent.pawn.thingIDNumber))
                {
                    return;
                }

                ExplosionTracker.StartExplosion(parent.pawn.thingIDNumber);

                // 创建爆炸效果
                GenExplosion.DoExplosion(
                    center: parent.pawn.PositionHeld,
                    map: parent.pawn.MapHeld,
                    radius: Props.ExplosionRadius,
                    damType: DamageDefOf.Bomb,
                    instigator: parent.pawn,
                    damAmount: Props.ExplosionDamage,
                    armorPenetration: 0f,
                    explosionSound: Props.ExplosionSound,
                    weapon: null,
                    projectile: null,
                    intendedTarget: null,
                    postExplosionSpawnThingDef: null,
                    postExplosionSpawnChance: 0f,
                    postExplosionSpawnThingCount: 0,
                    applyDamageToExplosionCellsNeighbors: false,
                    preExplosionSpawnThingDef: null,
                    preExplosionSpawnChance: 0f,
                    preExplosionSpawnThingCount: 0,
                    chanceToStartFire: Props.FireChance,
                    damageFalloff: false
                );

                ExplosionTracker.EndExplosion(parent.pawn.thingIDNumber);
            }
            catch (Exception ex)
            {
                Log.Error($"殉爆效果执行错误: {ex}");
                ExplosionTracker.EndExplosion(parent.pawn.thingIDNumber);
            }
        }
    }

    // 爆炸追踪器，防止对已死亡角色重复造成伤害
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

    // Harmony补丁：防止重复调用SetDead
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.SetDead))]
    public static class Pawn_HealthTracker_SetDead_Patch
    {
        private static bool Prefix(Pawn_HealthTracker __instance)
        {
            // 获取pawn实例（通过反射访问私有字段）

            // 如果Pawn已经死亡，跳过SetDead调用
            if (GetInstanceField(typeof(Pawn_HealthTracker), __instance, "pawn") is Pawn pawn && pawn.Dead)
            {
                return false;
            }
            return true;
        }

        // 反射辅助方法：获取私有字段
        private static object GetInstanceField(Type type, object instance, string fieldName)
        {
            BindingFlags bindFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            FieldInfo field = type.GetField(fieldName, bindFlags);
            return field?.GetValue(instance);
        }
    }
}