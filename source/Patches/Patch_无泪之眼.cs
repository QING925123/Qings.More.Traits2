using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 无泪之眼特性补丁
    /// 拥有此特性的Pawn受到的所有心情效果减半(x50%)
    /// </summary>
    [HarmonyPatch(typeof(Thought), nameof(Thought.MoodOffset))]
    public static class Patch_无泪之眼
    {
        private static TraitDef _traitDef;
        private static bool _defsInitialized = false;

        /// <summary>
        /// 后置补丁：修改心情返回值
        /// </summary>
        [HarmonyPostfix]
        public static void Postfix(Thought __instance, ref float __result)
        {
            try
            {
                // 快速失败：如果心情效果已经是0，不需要处理
                if (__result == 0f)
                {
                    return;
                }

                // 延迟初始化Def引用
                if (!_defsInitialized)
                {
                    InitializeDefs();
                }

                // 如果特性Def不存在，提前返回
                if (_traitDef == null)
                {
                    return;
                }

                // 检查Pawn是否有无泪之眼特性
                if (__instance.pawn?.story?.traits?.HasTrait(_traitDef) == true)
                {
                    // 心情效果减半
                    __result *= 0.5f;
                }
            }
            catch (System.Exception ex)
            {
                Log.Error($"[QING_Traits] 无泪之眼特性补丁错误: {ex}");
            }
        }

        /// <summary>
        /// 初始化Def引用
        /// </summary>
        private static void InitializeDefs()
        {
            _traitDef = QING_TraitsDefOf.QING_WLZX;
            _defsInitialized = true;
        }
    }
}
