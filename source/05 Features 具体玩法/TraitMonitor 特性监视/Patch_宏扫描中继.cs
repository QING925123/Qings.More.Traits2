using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 宏扫描中继科技补丁
    /// 当科技QING_TraitTech_T2_1完成后，特性宏扫描站电力消耗降低50%
    /// 通过Harmony Postfix拦截CompPowerTrader.PowerOutput的getter
    /// 使用ThingDef引用比较替代字符串比较，避免每帧对全图电力设备做字符串匹配
    /// </summary>
    [HarmonyPatch(typeof(CompPowerTrader), "get_PowerOutput")]
    [QingPatchOwner("Content")]
    internal static class Patch_宏扫描中继
    {
        /// <summary> 缓存的宏扫描站ThingDef引用，用于快速引用比较 </summary>
        private static readonly ThingDef _scannerDef;

        /// <summary>
        /// 宏扫描中继科技的 ResearchProjectDef 引用缓存
        /// 
        /// 性能优化说明：
        /// CompPowerTrader.PowerOutput 的 getter 会被电网系统每 tick 对每个用电设备读取，
        /// 属于典型的热路径。原实现在科技未完成期间每次调用都要执行
        /// DefDatabase&lt;ResearchProjectDef&gt;.GetNamedSilentFail("QING_TraitTech_T2_1")
        /// （一次字符串哈希 + 字典查找），长期运行下累积开销不可忽略。
        /// 现在改为只解析一次并缓存引用，命中后仅做一次引用比较 + IsFinished 判定。
        /// </summary>
        private static ResearchProjectDef _researchDef;

        /// <summary>
        /// 科技Def是否已完成解析
        /// 
        /// 注意：只有解析到非 null 的对象时才置为 true。
        /// 若在 Defs 尚未加载完成时把 null 当作"已解析"缓存下来，
        /// 会导致科技永远判定为不存在、减半效果永久失效。
        /// </summary>
        private static bool _researchDefResolved;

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
        /// 检查科技是否完成。
        ///
        /// 旧实现把 true 永久缓存，是跨存档污染源：
        /// 1.7 的 ResearchProjectDef.IsFinished 等价于
        ///   ProgressReal &gt;= Cost，而 ProgressReal =&gt; Find.ResearchManager.GetProgress(this)，
        /// 读的是当前存档的研究进度。A 档完成过该科技后，载入未完成的 B 档仍会减半电耗。
        /// 现在只缓存 Def 引用，完成状态每次实时判定（一次字典查找 + 一次浮点比较）。
        /// </summary>
        private static bool IsResearchCompleted()
        {
            // 首次（或尚未成功解析时）解析并缓存 Def 引用，只做一次字符串查找
            if (!_researchDefResolved)
            {
                _researchDef = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("QING_TraitTech_T2_1");
                _researchDefResolved = _researchDef != null;
            }

            if (_researchDef == null)
            {
                return false;
            }

            // 引用比较 + 完成状态判断，均为极低成本操作
            return _researchDef.IsFinished;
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
