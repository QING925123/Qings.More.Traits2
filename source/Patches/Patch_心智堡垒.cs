using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 心智堡垒特性补丁
    /// 让拥有心智堡垒特性的角色免疫PsychicDrone游戏事件的心灵影响
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_心智堡垒
    {
        private static TraitDef _traitDef;
        private static bool _defsInitialized = false;

        static Patch_心智堡垒()
        {
            Qing_PatchManager.Qing_EventSystem.OnThoughtWorkerCalculate += OnThoughtWorkerCalculate;
        }

        private static ThoughtState? OnThoughtWorkerCalculate(ThoughtWorker worker, Pawn pawn)
        {
            try
            {
                if (pawn == null)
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

                if (worker is ThoughtWorker_PsychicDrone && pawn.story != null && pawn.story.traits != null && pawn.story.traits.HasTrait(_traitDef))
                {
                    return ThoughtState.Inactive;
                }
            }
            catch (System.Exception ex)
            {
                Log.Error($"[QING_Traits] 心智堡垒特性补丁错误: {ex}");
            }

            return null;
        }

        private static void InitializeDefs()
        {
            _traitDef = TraitDef.Named("QING_XZBL");
            _defsInitialized = true;
        }
    }
}
