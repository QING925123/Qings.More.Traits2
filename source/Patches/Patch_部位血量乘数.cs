using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 部位血量乘数补丁
    /// 通过修改 BodyPartDef.GetMaxHealth 的返回值来实现部位血量的动态调整
    /// 设计理念：将"耐打"从减伤机制迁移到部位血量倍率，避免减伤导致的伤口、流血与疼痛表现失真
    /// </summary>
    [HarmonyPatch]
    public static class Patch_部位血量乘数
    {
        /// <summary>
        /// 缓存的 StatDef 引用，避免每次调用都从数据库查询
        /// </summary>
        private static StatDef cachedBodyPartMaxHealthFactorStat;

        /// <summary>
        /// 缓存的 Pawn_HealthTracker.pawn 字段信息，用于反射获取 Pawn
        /// </summary>
        internal static FieldInfo cachedPawnField;

        /// <summary>
        /// StatDef 的 defName 常量
        /// </summary>
        private const string StatDefName = "QING_BodyPartMaxHealthFactor";

        /// <summary>
        /// 获取部位血量乘数 StatDef（带缓存）
        /// </summary>
        private static StatDef GetBodyPartMaxHealthFactorStat()
        {
            if (cachedBodyPartMaxHealthFactorStat == null)
            {
                cachedBodyPartMaxHealthFactorStat = DefDatabase<StatDef>.GetNamedSilentFail(StatDefName);
            }
            return cachedBodyPartMaxHealthFactorStat;
        }

        /// <summary>
        /// 获取 Pawn 的部位血量乘数值
        /// </summary>
        /// <param name="pawn">目标 Pawn</param>
        /// <returns>部位血量乘数，默认为 1.0</returns>
        internal static float GetBodyPartMaxHealthFactor(Pawn pawn)
        {
            if (pawn == null)
            {
                return 1f;
            }

            try
            {
                StatDef stat = GetBodyPartMaxHealthFactorStat();
                if (stat == null)
                {
                    return 1f;
                }

                float factor = pawn.GetStatValue(stat);
                return ClampFactor(factor);
            }
            catch
            {
                return 1f;
            }
        }

        /// <summary>
        /// 将乘数限制在合理范围内
        /// </summary>
        /// <param name="factor">原始乘数</param>
        /// <returns>限制后的乘数</returns>
        private static float ClampFactor(float factor)
        {
            if (factor <= 0f)
            {
                return 1f;
            }
            if (factor < 0.05f)
            {
                return 0.05f;
            }
            if (factor > 100f)
            {
                return 100f;
            }
            return factor;
        }

        /// <summary>
        /// 补丁：修改身体部位的最大生命值
        /// 在 BodyPartDef.GetMaxHealth 方法执行后修改返回值
        /// </summary>
        [HarmonyPatch(typeof(BodyPartDef), nameof(BodyPartDef.GetMaxHealth))]
        [HarmonyPostfix]
        public static void BodyPartDef_GetMaxHealth_Postfix(Pawn pawn, ref float __result)
        {
            // 如果原始血量无效，直接返回
            if (__result <= 0f)
            {
                return;
            }

            // 获取部位血量乘数
            float factor = GetBodyPartMaxHealthFactor(pawn);

            // 如果乘数为 1，无需修改
            if (factor == 1f)
            {
                return;
            }

            // 应用乘数
            __result *= factor;

            // 向下取整，确保血量为整数
            __result = (float)Math.Floor((double)__result);

            // 确保最小血量为 1
            if (__result < 1f)
            {
                __result = 1f;
            }
        }

        /// <summary>
        /// 补丁：同步修改致死阈值
        /// 当身体部位血量增加时，致死阈值也需要相应增加
        /// 否则会出现"血厚但容易死"的矛盾情况
        /// </summary>
        [HarmonyPatch(typeof(Pawn_HealthTracker), "get_LethalDamageThreshold")]
        [HarmonyPostfix]
        public static void Pawn_HealthTracker_LethalDamageThreshold_Postfix(Pawn_HealthTracker __instance, ref float __result)
        {
            // 如果原始阈值无效，直接返回
            if (__result <= 0f)
            {
                return;
            }

            // 通过反射获取 Pawn
            Pawn pawn = GetPawnFromHealthTracker(__instance);
            if (pawn == null)
            {
                return;
            }

            // 获取部位血量乘数
            float factor = GetBodyPartMaxHealthFactor(pawn);

            // 如果乘数为 1，无需修改
            if (factor == 1f)
            {
                return;
            }

            // 应用乘数到致死阈值
            __result *= factor;
        }

        /// <summary>
        /// 通过反射从 Pawn_HealthTracker 获取 Pawn 实例
        /// </summary>
        /// <param name="healthTracker">健康追踪器实例</param>
        /// <returns>Pawn 实例，获取失败返回 null</returns>
        private static Pawn GetPawnFromHealthTracker(Pawn_HealthTracker healthTracker)
        {
            if (healthTracker == null)
            {
                return null;
            }

            try
            {
                // 缓存字段信息
                if (cachedPawnField == null)
                {
                    cachedPawnField = AccessTools.Field(typeof(Pawn_HealthTracker), "pawn");
                }

                // 通过反射获取 pawn 字段值
                return cachedPawnField?.GetValue(healthTracker) as Pawn;
            }
            catch
            {
                return null;
            }
        }
    }
}
