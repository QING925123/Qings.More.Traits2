using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 灵能焦点消耗工具
    /// 统一读取角色身上的 QING_PsyfocusCostFactor，避免每处补丁重复查 Def
    /// </summary>
    internal static class PsyfocusCostUtility
    {
        /// <summary>自定义属性 defName</summary>
        private const string StatDefName = "QING_PsyfocusCostFactor";

        /// <summary>属性定义缓存（跨调用复用，避免每次 GetNamed）</summary>
        private static StatDef cachedStatDef;

        /// <summary>
        /// 读取角色的灵能消耗倍率
        /// 属性缺失或数值异常时回退为 1（不改变原版行为）
        /// </summary>
        internal static float GetFactor(Pawn pawn)
        {
            if (pawn == null) return 1f;

            StatDef statDef = cachedStatDef ?? (cachedStatDef = DefDatabase<StatDef>.GetNamedSilentFail(StatDefName));
            if (statDef == null) return 1f;

            float factor = pawn.GetStatValue(statDef, true, -1);
            if (float.IsNaN(factor) || float.IsInfinity(factor)) return 1f;
            return Mathf.Max(0f, factor);
        }
    }

    /// <summary>
    /// 灵能实际消耗补丁
    /// 原版 Ability.FinalPsyfocusCost 是扣费与队列预估的统一入口，
    /// 在这里乘上角色倍率即可覆盖实际施放、排队检查与工具提示中的数值计算。
    /// </summary>
    [HarmonyPatch(typeof(Ability), nameof(Ability.FinalPsyfocusCost))]
    [QingPatchOwner("Content")]
    internal static class Patch_Ability_FinalPsyfocusCost
    {
        [HarmonyPostfix]
        public static void Postfix(Ability __instance, ref float __result)
        {
            // 无消耗技能（含非灵能技能）完全不受影响
            if (__result <= 0f) return;

            Pawn pawn = __instance?.pawn;
            if (pawn == null) return;

            float factor = PsyfocusCostUtility.GetFactor(pawn);
            if (Mathf.Approximately(factor, 1f)) return;

            __result = Mathf.Max(0f, __result * factor);
        }
    }

    /// <summary>
    /// 灵能按钮右上角消耗显示补丁
    /// 原版 Command_Psycast.TopRightLabel 直接显示 def.PsyfocusCost 基础值，
    /// 倍率不为 1 时改为显示实际消耗，避免 UI 与实际扣费不一致。
    /// 倍率为 1 时返回 true，完全交给原版逻辑。
    /// </summary>
    [HarmonyPatch(typeof(Command_Psycast), nameof(Command_Psycast.TopRightLabel), MethodType.Getter)]
    [QingPatchOwner("Content")]
    internal static class Patch_Command_Psycast_TopRightLabel
    {
        [HarmonyPrefix]
        public static bool Prefix(Command_Psycast __instance, ref string __result)
        {
            if (__instance == null) return true;

            Ability ability = __instance.Ability;
            Pawn pawn = __instance.Pawn;
            AbilityDef def = ability?.def;
            if (def == null || pawn == null) return true;

            float factor = PsyfocusCostUtility.GetFactor(pawn);
            if (Mathf.Approximately(factor, 1f)) return true;

            // 以下文本结构对齐原版 Command_Psycast.TopRightLabel，
            // 只把焦点消耗部分乘上实际倍率
            string text = "";
            if (def.EntropyGain > float.Epsilon)
            {
                text += "NeuralHeatLetter".Translate() + ": " + def.EntropyGain.ToString() + "\n";
            }

            if (def.PsyfocusCost > float.Epsilon)
            {
                string costText;
                if (!def.AnyCompOverridesPsyfocusCost)
                {
                    costText = (def.PsyfocusCost * factor).ToStringPercent();
                }
                else
                {
                    FloatRange range = def.PsyfocusCostRange;
                    if (!(range.Span > float.Epsilon))
                    {
                        costText = (range.max * factor).ToStringPercent();
                    }
                    else
                    {
                        costText = range.min * factor * 100f + "-" + (range.max * factor).ToStringPercent();
                    }
                }

                text += "PsyfocusLetter".Translate() + ": " + costText;
            }

            __result = text.TrimEndNewlines();
            return false;
        }
    }
}
