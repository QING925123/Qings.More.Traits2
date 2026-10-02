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
            Harmony harmony = new("rimworld.qing.traits.carryingcapacity");
            
            // 负重倍率补丁
            harmony.Patch(
                AccessTools.Method(typeof(MassUtility), nameof(MassUtility.Capacity)),
                postfix: new HarmonyMethod(typeof(Patch_负重倍率), nameof(CarryCapacityChange))
            );
        }
        
        /// <summary>
        /// 负重倍率补丁
        /// </summary>
        /// <param name="__result">结果</param>
        /// <param name="p">角色</param>
        /// <param name="explanation">解释</param>
        public static void CarryCapacityChange(ref float __result, Pawn p, StringBuilder explanation = null)
        {
            if (!MassUtility.CanEverCarryAnything(p))
            {
                return;
            }
            
            // 应用负重倍率
            float capacityFactor = p.GetStatValue(QING_Traits.QING_TraitsDefOf.QING_CarryingCapacityFactor);
            float originalCapacity = __result;
            float finalCapacity = originalCapacity * capacityFactor;
            
            // 更新结果
            __result = finalCapacity;
            
            // 处理解释
            if (explanation != null && capacityFactor != 1f)
            {
                if (explanation.Length > 0)
                {
                    explanation.AppendLine();
                }
                
                explanation.Append("    - 负重倍率: " + capacityFactor.ToStringPercent() + " (" + originalCapacity.ToStringMass() + " → " + finalCapacity.ToStringMass() + ")");
            }
        }
    }
}
