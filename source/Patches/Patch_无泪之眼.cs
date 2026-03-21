using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 无泪之眼特性补丁
    /// 拥有此特性的Pawn受到的所有心情效果减半(x50%)
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_无泪之眼
    {
        private static TraitDef _traitDef;
        private static bool _defsInitialized = false;

        static Patch_无泪之眼()
        {
            Qing_PatchManager.Qing_EventSystem.OnMoodOffsetCalculated += OnMoodOffsetCalculated;
        }

        private static float? OnMoodOffsetCalculated(Pawn pawn, Thought thought, float moodOffset)
        {
            try
            {
                if (moodOffset == 0f)
                {
                    return null;
                }

                if (!_defsInitialized)
                {
                    InitializeDefs();
                }

                if (_traitDef == null)
                {
                    return null;
                }

                if (pawn?.story?.traits?.HasTrait(_traitDef) == true)
                {
                    return moodOffset * 0.5f;
                }
            }
            catch (System.Exception ex)
            {
                Log.Error($"[QING_Traits] 无泪之眼特性补丁错误: {ex}");
            }

            return null;
        }

        private static void InitializeDefs()
        {
            _traitDef = QING_TraitsDefOf.QING_WLZX;
            _defsInitialized = true;
        }
    }
}
