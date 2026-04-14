using HarmonyLib;
using RimWorld;
using Verse;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Linq;

namespace QING_Traits.Patches
{
    [StaticConstructorOnStartup]
    public static class Patch_技能遗忘速度
    {
        private static bool HasVSEMod => ModsConfig.IsActive("OskarPotocki.VanillaSkillsExpanded");

        static Patch_技能遗忘速度()
        {
            if (!HasVSEMod)
            {
                Qing_PatchManager.Qing_EventSystem.OnSkillForgetRateCalculated += OnSkillForgetRateCalculated;
            }
        }

        private static float? OnSkillForgetRateCalculated(SkillRecord skillRecord, float forgetRate)
        {
            try
            {
                if (HasVSEMod || skillRecord == null)
                {
                    return null;
                }

                Pawn pawn = Traverse.Create(skillRecord).Field("pawn").GetValue<Pawn>();
                if (pawn == null)
                {
                    return null;
                }

                // 检查 QING_SkillForgetRateFactor 是否存在
                if (QING_TraitsDefOf.QING_SkillForgetRateFactor == null)
                {
                    return null;
                }

                float factor = pawn.GetStatValue(QING_TraitsDefOf.QING_SkillForgetRateFactor, true);
                return forgetRate * factor;
            }
            catch (System.Exception ex)
            {
                Log.Error($"[QING_Traits] 技能遗忘速度补丁错误: {ex}");
                return null;
            }
        }
    }
}
