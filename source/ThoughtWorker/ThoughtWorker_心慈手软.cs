using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_Pawn_Kill
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit)
        {
            try
            {
                // 获取击杀者（使用模式匹配）
                if (dinfo?.Instigator is not Pawn { RaceProps.Humanlike: true } killer) return;

                // 检查被杀者是人类且击杀者有心慈手软特性
                if (__instance.RaceProps.Humanlike &&
                    killer.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_XCSR", false)) == true)
                {
                    // 添加心情记忆（使用模式匹配）
                    if (ThoughtMaker.MakeThought(ThoughtDef.Named("QING_XCSR_KilledHuman")) is Thought_Memory memory)
                    {
                        killer.needs?.mood?.thoughts?.memories?.TryGainMemory(memory);
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"心慈手软特性错误: {ex}");
            }
        }
    }


}