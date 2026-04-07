using HarmonyLib;
using RimWorld;
using Verse;
using System.Text;

namespace QING_Traits.Patches
{
    [StaticConstructorOnStartup]
    public static class Patch_负重倍率
    {
        static Patch_负重倍率()
        {
            Harmony harmony = new Harmony("rimworld.qing.traits.carryingcapacity");
            
            // 负重倍率补丁
            harmony.Patch(
                AccessTools.Method(typeof(MassUtility), nameof(MassUtility.Capacity)),
                prefix: new HarmonyMethod(typeof(Patch_负重倍率), nameof(CarryCapacityChange))
            );
        }
        
        /// <summary>
        /// 负重倍率补丁
        /// </summary>
        /// <param name="__result">结果</param>
        /// <param name="p">角色</param>
        /// <param name="explanation">解释</param>
        /// <returns>是否继续执行原方法</returns>
        public static bool CarryCapacityChange(ref float __result, Pawn p, StringBuilder explanation = null)
        {
            if (!MassUtility.CanEverCarryAnything(p))
            {
                __result = 0f;
                return false;
            }
            
            // 计算基础负重
            float baseCapacity = p.BodySize * p.GetStatValue(StatDefOf.CarryingCapacity, true, -1);
            
            // 应用负重倍率
            float capacityFactor = p.GetStatValue(QING_Traits.QING_TraitsDefOf.QING_CarryingCapacityFactor);
            float finalCapacity = baseCapacity * capacityFactor;
            
            if (explanation == null)
            {
                __result = finalCapacity;
                return false;
            }
            
            if (explanation.Length > 0)
            {
                explanation.AppendLine();
            }
            
            explanation.Append("  - " + p.LabelShortCap + ": " + finalCapacity.ToStringMassOffset());
            
            if (capacityFactor != 1f)
            {
                explanation.AppendLine();
                explanation.Append("    - 负重倍率: " + capacityFactor.ToStringPercent());
            }
            
            __result = finalCapacity;
            return false;
        }
    }
}
