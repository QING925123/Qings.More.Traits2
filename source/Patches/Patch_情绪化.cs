using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 情绪化特性补丁
    /// 拥有此特性的Pawn受到的所有心情效果翻倍(x200%)
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_情绪化
    {
        private static TraitDef _traitDef;
        private static bool _defsInitialized = false;

        static Patch_情绪化()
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
                    return moodOffset * 2f;
                }
            }
            catch (System.Exception ex)
            {
                Log.Error($"[QING_Traits] 情绪化特性补丁错误: {ex}");
            }

            return null;
        }

        private static void InitializeDefs()
        {
            _traitDef = QING_TraitsDefOf.QING_QXH;
            _defsInitialized = true;
        }
    }
}