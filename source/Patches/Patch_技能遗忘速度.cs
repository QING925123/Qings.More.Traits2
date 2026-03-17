using HarmonyLib;
using RimWorld;
using Verse;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Linq;

namespace QING_Traits.Patches
{
    // 技能遗忘速度补丁
    [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.Interval))]
    public static class Qing_SkillForgetRatePatch
    {
        // 检查是否存在原版技能拓展（VSE）模组
        private static bool HasVSEMod => ModsConfig.IsActive("OskarPotocki.VanillaSkillsExpanded");

        // Transpiler补丁，修改遗忘速度计算
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // 如果存在VSE模组，不应用我们的补丁，避免冲突
            if (HasVSEMod)
            {
                foreach (CodeInstruction instruction in instructions)
                {
                    yield return instruction;
                }
                yield break;
            }

            // 转换为列表以便于操作
            List<CodeInstruction> codeInstructions = instructions.ToList();
            bool foundStloc0 = false;
            
            for (int i = 0; i < codeInstructions.Count; i++)
            {
                CodeInstruction instruction = codeInstructions[i];
                yield return instruction;
                
                // 查找存储遗忘值的指令，并且确保这是第一个Stloc_0指令
                if (!foundStloc0 && instruction.opcode == OpCodes.Stloc_0)
                {
                    foundStloc0 = true;
                    // 在存储遗忘值后，应用我们的遗忘速度倍率
                    yield return new CodeInstruction(OpCodes.Ldloc_0, null);
                    yield return new CodeInstruction(OpCodes.Ldarg_0, null);
                    yield return CodeInstruction.Call(typeof(Qing_SkillForgetRatePatch), "GetSkillForgetRateFactor", null, null);
                    yield return new CodeInstruction(OpCodes.Mul, null);
                    yield return new CodeInstruction(OpCodes.Stloc_0, null);
                }
            }
        }

        // 获取技能遗忘速度倍率
        public static float GetSkillForgetRateFactor(SkillRecord skillRecord)
        {
            // 获取pawn对象
            Pawn pawn = Traverse.Create(skillRecord).Field("pawn").GetValue<Pawn>();
            if (pawn == null)
            {
                return 1f;
            }
            return pawn.GetStatValue(QING_TraitsDefOf.QING_SkillForgetRateFactor, true);
        }
    }

    // 注册补丁 - 注意：不再使用PatchAll，避免重复注册所有补丁
    // [StaticConstructorOnStartup] - 注释掉，避免重复注册
    // public static class Qing_PatchRegistrar
    // {
    //     static Qing_PatchRegistrar()
    //     {
    //         // 创建Harmony实例
    //         var harmony = new Harmony("QING_Traits.SkillForgetRate");
    //
    //         // 注册补丁 - 不再使用PatchAll，避免重复注册
    //         // harmony.PatchAll();
    //     }
    // }
}
