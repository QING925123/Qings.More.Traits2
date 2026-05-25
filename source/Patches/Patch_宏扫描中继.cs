using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 宏扫描中继科技补丁
    /// 当科技QING_TraitTech_T2_1完成后，特性宏扫描站电力消耗降低50%
    /// 通过Harmony Postfix拦截CompPowerTrader.PowerOutput的getter
    /// 使用ThingDef引用比较替代字符串比较，避免每帧对全图电力设备做字符串匹配
    /// </summary>
    [HarmonyPatch(typeof(CompPowerTrader), "get_PowerOutput")]
    public static class Patch_宏扫描中继
    {
        /// <summary> 科技完成状态缓存：null=未检查，true=已完成，false=未完成 </summary>
        private static bool? _researchCompleted;

        /// <summary> 缓存的宏扫描站ThingDef引用，用于快速引用比较 </summary>
        private static readonly ThingDef _scannerDef;

        /// <summary>
        /// CompPowerTrader.PowerOutput getter 的后缀补丁
        /// 当父建筑是特性宏扫描站且科技已完成时，电力消耗减半
        /// </summary>
        [HarmonyPostfix]
        public static void Postfix(CompPowerTrader __instance, ref float __result)
        {
            if (__result >= 0f) return;

            Thing parent = __instance.parent;
            if (parent == null) return;

            if (parent.def != _scannerDef) return;

            if (!IsResearchCompleted()) return;

            __result *= 0.5f;
        }

        /// <summary>
        /// 检查科技是否完成（带缓存）
        /// 科技完成是单向的，一旦为true则永久缓存
        /// </summary>
        private static bool IsResearchCompleted()
        {
            if (_researchCompleted == true) return true;

            ResearchProjectDef research = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("QING_TraitTech_T2_1");
            if (research != null && research.IsFinished)
            {
                _researchCompleted = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 静态构造：缓存ThingDef引用
        /// </summary>
        static Patch_宏扫描中继()
        {
            _scannerDef = ThingDef.Named("QING_TraitMacroScanner");
        }
    }
}
