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
        /// <summary>
        /// 获取配置属性
        /// </summary>
        public HediffCompProperties_DeathEffectManager Props => (HediffCompProperties_DeathEffectManager)props;

        /// <summary>
        /// 当组件被添加到健康状态时
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
        }

        /// <summary>
        /// 当健康状态被添加到pawn时
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            
            Log.Message($"[QING_Traits] 死亡效果管理器：健康状态被添加到pawn {parent.pawn.Name}");
            // 初始化效果
            InitializeEffects();
        }

        /// <summary>
        /// 初始化效果
        /// </summary>
        private void InitializeEffects()
        {
            Log.Message($"[QING_Traits] 死亡效果管理器：开始初始化效果");
            // 调用配置的ResolveReferences方法
            Props.ResolveReferences();
            Log.Message($"[QING_Traits] 死亡效果管理器：初始化完成，效果数量={Props.deathEffects.Count}");
        }

        /// <summary>
        /// 当pawn死亡时触发
        /// </summary>
        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);

            // 只在宿主实际死亡且存在死亡效果时执行
            if (parent?.pawn != null && parent.pawn.Dead && Props.deathEffects.Count > 0)
            {
                Log.Message($"[QING_Traits] 死亡效果管理器：检测到pawn死亡，准备执行{Props.deathEffects.Count}个死亡效果");
                
                // 直接执行死亡效果，但添加严格的检查
                ExecuteDeathEffects();
            }
            else if (parent?.pawn == null)
            {
                Log.Message($"[QING_Traits] 死亡效果管理器：parent.pawn为null，跳过执行");
            }
            else if (!parent.pawn.Dead)
            {
                Log.Message($"[QING_Traits] 死亡效果管理器：pawn未死亡，跳过执行");
            }
            else if (Props.deathEffects.Count == 0)
            {
                Log.Message($"[QING_Traits] 死亡效果管理器：没有配置死亡效果");
            }
        }

        /// <summary>
        /// 执行所有死亡效果
        /// </summary>
        private void ExecuteDeathEffects()
        {
            try
            {
                // 再次检查pawn状态
                if (parent?.pawn == null || !parent.pawn.Dead)
                {
                    Log.Message($"[QING_Traits] 死亡效果管理器：pawn状态异常，跳过执行");
                    return;
                }

                Log.Message($"[QING_Traits] 死亡效果管理器：开始执行死亡效果");
                
                // 防止重复执行
                if (DeathEffectTracker.IsExecuting(parent.pawn.thingIDNumber))
                {
                    Log.Message($"[QING_Traits] 死亡效果管理器：正在执行中，跳过");
                    return;
                }

                DeathEffectTracker.StartExecution(parent.pawn.thingIDNumber);
                Log.Message($"[QING_Traits] 死亡效果管理器：已标记为执行中");

                // 保存pawn的位置和地图信息，避免在执行过程中pawn被销毁导致的空引用
                IntVec3 position = parent.pawn.PositionHeld;
                Map map = parent.pawn.MapHeld;

                // 按顺序执行所有死亡效果
                int index = 0;
                foreach (var effect in Props.deathEffects)
                {
                    try
                    {
                        // 执行前再次检查pawn状态和地图信息
                        if (parent?.pawn == null || !parent.pawn.Dead || map == null)
                        {
                            Log.Message($"[QING_Traits] 死亡效果管理器：执行过程中pawn状态异常，跳过后续效果");
                            break;
                        }

                        Log.Message($"[QING_Traits] 死亡效果管理器：执行第{index + 1}个效果: {effect.label}");
                        effect.Execute(parent.pawn);
                        Log.Message($"[QING_Traits] 死亡效果管理器：第{index + 1}个效果执行完成");
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"[QING_Traits] 死亡效果执行错误 (效果: {effect.label}): {ex}");
                    }
                    index++;
                }

                DeathEffectTracker.EndExecution(parent.pawn.thingIDNumber);
                Log.Message($"[QING_Traits] 死亡效果管理器：执行完成，已清除执行标记");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 死亡效果管理器执行错误: {ex}");
                // 确保即使发生异常也能清除执行标记
                if (parent?.pawn != null)
                {
                    DeathEffectTracker.EndExecution(parent.pawn.thingIDNumber);
                }
            }
        }

        /// <summary>
        /// 获取状态显示文本
        /// </summary>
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
    /// 死亡效果执行追踪器
    /// </summary>
    public static class DeathEffectTracker
    {
        private static readonly HashSet<int> executingPawns = [];

        /// <summary>
        /// 检查pawn是否正在执行死亡效果
        /// </summary>
        public static bool IsExecuting(int pawnId)
        {
            return executingPawns.Contains(pawnId);
        }

        /// <summary>
        /// 开始执行死亡效果
        /// </summary>
        public static void StartExecution(int pawnId)
        {
            executingPawns.Add(pawnId);
        }

        /// <summary>
        /// 结束执行死亡效果
        /// </summary>
        public static void EndExecution(int pawnId)
        {
            executingPawns.Remove(pawnId);
        }
    }

    /// <summary>
    /// 爆炸追踪器，防止对已死亡角色重复造成伤害
    /// </summary>
    public static class ExplosionTracker
    {
        private static readonly HashSet<int> explodingPawns = [];

        /// <summary>
        /// 检查pawn是否正在爆炸
        /// </summary>
        public static bool IsExploding(int pawnId)
        {
            return explodingPawns.Contains(pawnId);
        }

        /// <summary>
        /// 开始爆炸
        /// </summary>
        public static void StartExplosion(int pawnId)
        {
            explodingPawns.Add(pawnId);
        }

        /// <summary>
        /// 结束爆炸
        /// </summary>
        public static void EndExplosion(int pawnId)
        {
            explodingPawns.Remove(pawnId);
        }
    }
    
    // Harmony补丁：防止重复调用SetDead（独立于殉爆组件）
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.SetDead))]
    public static class DeathEffect_Pawn_HealthTracker_SetDead_Patch
    {
        private static bool Prefix(Pawn_HealthTracker __instance)
        {
            // 获取pawn实例（通过反射访问私有字段）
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

    // Harmony补丁：防止Mote被重复销毁
    [HarmonyPatch(typeof(Thing), nameof(Thing.Destroy))]
    public static class DeathEffect_Thing_Destroy_Patch
    {
        private static bool Prefix(Thing __instance, DestroyMode mode = DestroyMode.Vanish)
        {
            // 如果Thing已经被销毁，直接返回false，跳过销毁操作
            if (__instance.Destroyed)
            {
                return false;
            }
            return true;
        }
    }
}