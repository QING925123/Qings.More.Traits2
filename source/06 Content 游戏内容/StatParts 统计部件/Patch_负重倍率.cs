using HarmonyLib;
using RimWorld;
using Verse;
using System.Text;

namespace QING_Traits.Patches
{
    [StaticConstructorOnStartup]
    internal static class Patch_负重倍率
    {
        static Patch_负重倍率()
        {
            // 直接从总线取主干通道实例。
            // 历史上这里自建 Harmony("rimworld.qing.traits.carryingcapacity")，命名前缀不符合
            // Q.M.Patch.* 规范，且卸载时要单独点名；现已迁回主干——
            // 补丁行为一字未改，只是归属与卸载粒度统一到了总线。
            Harmony harmony = QING_Traits.PatchSystem.PatchRegistry.MainHarmony;
            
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
            // 探险家的远行负重是固定千克数，放在倍率之后，避免与手持件数混淆。
            float extra = Hediff_Exploration.For(p)?.ExtraMass ?? 0f;
            __result = finalCapacity + extra;
            
            // 处理解释
            if (explanation != null && capacityFactor != 1f)
            {
                if (explanation.Length > 0)
                {
                    explanation.AppendLine();
                }
                
                // 玩家可见：这一行会渲染进原版 Stat 详情面板的解释区，
                // 因此走 Keyed 翻译 key（中英双语见 Languages\*\Keyed\QING_UI.xml）
                explanation.Append("QING_CarryCapacity_Explanation".Translate(
                    capacityFactor.ToStringPercent(),
                    originalCapacity.ToStringMass(),
                    finalCapacity.ToStringMass()));
            }
            if (explanation != null && extra > 0)
            {
                if (explanation.Length > 0) explanation.AppendLine();
                explanation.Append("QING_Explorer_Mass".Translate(extra.ToStringMass()).ToString());
            }
        }
    }
}
